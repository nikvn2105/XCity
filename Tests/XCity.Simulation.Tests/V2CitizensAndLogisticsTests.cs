using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [Collection("V2 allocation measurements")]
    public sealed class V2CitizensAndLogisticsTests
    {
        // The river follows the map centre; bank coordinates were measured on a 512-cell map.
        private const int RiverShift = (MapGenerator.Size - 512) * 2;

        private static Vec3 P(float x, float z) => new Vec3(x, 0, z);
        private static Vec2 Xz(Vec3 p) => new Vec2(p.X, p.Z);
        private static EntityId Road(RoadNetworkV2 roads, EntityId at, Vec3 from, Vec3 to) =>
            roads.AddEdge(at, roads.AddNode(to), CubicBezier3D.Line(from, to), RoadKind.Street);

        [Theory]
        [InlineData(512f, 16f)]
        [InlineData(10000000f, 10000000f)]
        public void NearestSidewalkNodePreservesRadiusAndTieRulesAcrossGraphRebuild(float worldSize, float bucketSize)
        {
            var roads = new RoadNetworkV2(worldSize, bucketSize);
            var terrain = new ContinuousHeightmap(129, 4);
            var graph = new LaneGraph();
            graph.Build(roads, terrain);
            var original = new CitizenSimulationV2(graph, new TrafficSignalSystemV2(roads, graph));

            var from = P(64, 0);
            Assert.True(Road(roads, roads.AddNode(from), from, P(192, 0)).IsValid);
            graph.Build(roads, terrain);
            var rebuilt = new CitizenSimulationV2(graph, new TrafficSignalSystemV2(roads, graph));
            var first = graph.Sidewalks.Nodes[0].Position;
            var center = new Vec2(first.X, 0);
            float distanceSq = first.Z * first.Z;
            Assert.Contains(graph.Sidewalks.Nodes, node =>
                node.Id != 0 && node.Position.X == first.X && node.Position.Z == -first.Z);

            Assert.Equal(-1, original.FindNearestNode(center, 10000f));
            Assert.Equal(0, rebuilt.FindNearestNode(center));
            Assert.Equal(0, rebuilt.FindNearestNode(center, 10000f));
            Assert.Equal(-1, rebuilt.FindNearestNode(center, distanceSq));
            Assert.Equal(0, rebuilt.FindNearestNode(center, MathF.BitIncrement(distanceSq)));
            Assert.Equal(0, rebuilt.FindNearestNode(Xz(first), float.Epsilon));
            Assert.Equal(-1, rebuilt.FindNearestNode(Xz(first), 0f));
            Assert.Equal(-1, rebuilt.FindNearestNode(center, -1f));
            Assert.Equal(-1, rebuilt.FindNearestNode(center, float.NegativeInfinity));
            Assert.Equal(-1, rebuilt.FindNearestNode(center, float.NaN));
            Assert.Equal(-1, rebuilt.FindNearestNode(new Vec2(float.NaN, 0), 10000f));
            Assert.Equal(-1, rebuilt.FindNearestNode(new Vec2(0, float.PositiveInfinity)));
            Assert.Equal(-1, rebuilt.FindNearestNode(new Vec2(float.MaxValue, 0), float.MaxValue));
            Assert.Equal(-1, rebuilt.FindNearestNode(new Vec2(float.MaxValue, 0)));
        }

        private sealed class City
        {
            internal readonly ContinuousHeightmap Map;
            internal readonly RoadNetworkV2 Roads;
            internal readonly LaneGraph Graph = new LaneGraph();
            internal readonly BuildingManagerV2 Buildings;
            internal readonly VehicleSimulationV2 Vehicles;
            internal readonly ZoneStripSystem Zones;
            internal EntityId LastEdge;
            internal City(bool zones = false, bool gate = false, bool longWasteRoute = false)
            {
                Map = new ContinuousHeightmap(longWasteRoute ? 513 : 129, 4);
                Roads = new RoadNetworkV2(Map.WorldSize);
                var position = P(20, 90);
                var node = Roads.AddNode(position);
                var junctions = longWasteRoute ? new[] { 95, 205, 370, 535, 700, 865, 1030, 1195, 1360, 1525, 1690, 1855, 2020 } :
                    new[] { 95, 205, 300, 460 };
                foreach (int x in junctions)
                {
                    var nextPosition = P(x, 90);
                    var next = Roads.AddNode(nextPosition, isMapGate: gate && x == 460);
                    LastEdge = Roads.AddEdge(node, next, CubicBezier3D.Line(position, nextPosition), RoadKind.Street);
                    node = next;
                    position = nextPosition;
                }
                if (zones) Zones = new ZoneStripSystem(Roads, Map);
                Buildings = zones ? new BuildingManagerV2(Roads, Map, 2000000, Zones) { BypassPollutionSeparation = true } : new BuildingManagerV2(Roads, Map, 2000000) { BypassPollutionSeparation = true };
                Graph.Build(Roads, Map);
                Vehicles = new VehicleSimulationV2(Roads, Graph, new TrafficSignalSystemV2(Roads, Graph));
            }

            internal BuildingEntity Place(BuildingModel model, float x, float z = 105)
            {
                Assert.True(Buildings.TryPlaceManual(model, new Vec2(x, z), 0, 1, out var command), model.ToString());
                Assert.True(Buildings.TryGet(command.BuildingId, out var building));
                return building;
            }
            internal void TickVehicles() => Vehicles.Step(.1f);
        }

        [Theory]
        [InlineData(BuildingModel.Landfill, 1500, 450, 1100)]
        [InlineData(BuildingModel.Incinerator, 1800, 1350, 1400)]
        [InlineData(BuildingModel.RecyclingCentre, 1800, 1350, 1400)]
        public void WasteRadiusCoversAndDispatchesAlongLongRoutes(BuildingModel model, int radius, int capacity, int distance)
        {
            var city = new City(longWasteRoute: true);
            var depot = city.Place(model, 148);
            float depotGate = depot.Access.RoadPoint.X;
            var inside = city.Place(BuildingModel.RowHouse, depotGate + distance, 75);
            var outside = city.Place(BuildingModel.RowHouse, depotGate + radius + 40, 75);
            city.Buildings.GetSimulationRef(depot.Id).Powered = true;
            city.Buildings.GetSimulationRef(inside.Id).ResidentCount = 12;
            city.Buildings.GetSimulationRef(outside.Id).ResidentCount = 12;
            Assert.NotEqual(depot.Access.EdgeId, inside.Access.EdgeId);
            Assert.Equal(radius, ServiceCoverageV2.Source(depot).Radius);
            Assert.Equal(capacity, GarbageCatalog.Get(model).Capacity);

            var services = new ServiceCoverageV2();
            services.Refresh(city.Buildings);
            Assert.True(ServiceCoverageV2.HasGarbageService(city.Buildings.GetSimulationRef(inside.Id)));
            Assert.False(ServiceCoverageV2.HasGarbageService(city.Buildings.GetSimulationRef(outside.Id)));
            Assert.Equal(6, services.GarbageProduced);
            Assert.Equal(3, services.GarbageCollected);

            var planner = new AccessTrips(city.Graph, city.Vehicles);
            Assert.True(float.IsFinite(planner.Plan(depot.Access, inside.Access, VehicleRole.Garbage, out _, out _)));
            long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 20; i++)
            {
                services.Refresh(city.Buildings);
                planner.Plan(depot.Access, inside.Access, VehicleRole.Garbage, out _, out _);
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);

            var waste = new WasteCollectionV2(city.Buildings, city.Graph, city.Vehicles);
            waste.Step(.1f);
            Assert.Equal(1, waste.Deployed(depot.Id));
            allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                city.TickVehicles();
                waste.Step(.1f);
            }
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - allocatedBefore);

            for (int i = 0; i < 4000 && waste.DeliveredLoads == 0; i++)
            {
                city.TickVehicles();
                waste.Step(.1f);
            }
            Assert.Equal(1, waste.DeliveredLoads);

            // The next tour includes dispatch, path searches, collection and return with warmed buffers.
            allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 4000 && waste.DeliveredLoads < 2; i++)
            {
                city.TickVehicles();
                waste.Step(.1f);
            }
            long tourBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
            Assert.Equal(2, waste.DeliveredLoads);
            Assert.Equal(0, tourBytes);

            Assert.True(city.Roads.RemoveEdge(EdgeAt(city, 300)));
            services.Refresh(city.Buildings);
            Assert.False(ServiceCoverageV2.HasGarbageService(city.Buildings.GetSimulationRef(inside.Id)));
            Assert.Equal(0, services.GarbageCollected);
        }

        private static (LaneGraph graph, TrafficSignalSystemV2 signals, SidewalkEdge crossing) RedCrosswalk()
        {
            var roads = new RoadNetworkV2(512);
            var center = P(130, 130);
            var node = roads.AddNode(center, hasTrafficLight: true);
            Road(roads, node, center, P(40, 130)); Road(roads, node, center, P(220, 130));
            Road(roads, node, center, P(130, 40)); Road(roads, node, center, P(130, 220));
            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph, 2);
            SidewalkEdge crossing = null;
            foreach (var edge in graph.Sidewalks.Edges)
                if (edge.IsCrosswalk && !signals.IsPedestrianCrosswalkGreen(node, edge.RoadEdgeId)) { crossing = edge; break; }
            Assert.NotNull(crossing);
            return (graph, signals, crossing);
        }

        [Theory]
        [InlineData(.5f)]
        [InlineData(2f)]
        public void DirectResidentReleasesFinalCrosswalkAndWalkerOnlyOnArrival(float lastStep)
        {
            var (graph, signals, crossing) = RedCrosswalk();
            var citizens = new CitizenSimulationV2(graph, signals);
            var trip = new ResidentTripV2(73, new EntityId(1, 1), new EntityId(6, 1), 7, ResidentTripPurposeV2.Work, false);
            var id = citizens.SpawnTrip(crossing.From, crossing.To, 35, crossing.Length, trip);
            citizens.Step(2f);
            Assert.True(citizens.IsAlive(id));
            Assert.Equal(0f, citizens.WalkingSpeed(id));
            Assert.False(Occupied());

            for (int i = 0; i < 1000 && !signals.CanStartCrossing(crossing.JunctionNodeId, crossing.RoadEdgeId); i++)
                signals.Step(.05f);
            citizens.Step(.5f);
            Assert.True(Occupied());
            Assert.True(citizens.TryGetResidentTrip(id, out var active));
            Assert.Equal(trip, active);
            citizens.Step(lastStep);
            Assert.False(Occupied());
            Assert.False(citizens.IsAlive(id));
            Assert.Empty(citizens.Citizens);

            var next = citizens.Spawn(crossing.From, crossing.To, 1, crossing.Length);
            Assert.Equal(id.Index, next.Index);
            Assert.NotEqual(id, next);
            Assert.False(citizens.Remove(id));
            Assert.False(citizens.SampleCitizenPose(id, out _, out _, out _));
            Assert.False(citizens.TryGetResidentTrip(next, out _));
            citizens.Step(.5f);
            Assert.True(Occupied());
            citizens.Step(.5f);
            Assert.False(Occupied());
            Assert.True(citizens.IsAlive(next));

            var repeat = citizens.SpawnTrip(crossing.From, crossing.To, 35, crossing.Length, trip);
            Assert.True(citizens.IsAlive(repeat));
            long before = GC.GetAllocatedBytesForCurrentThread();
            citizens.Step(1f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.False(citizens.IsAlive(repeat));
            Assert.True(citizens.IsAlive(next));

            bool Occupied()
            {
                for (int i = 0; i < graph.Connectors.Count; i++)
                    if (signals.PedestriansOccupy(i)) return true;
                return false;
            }
        }

        [Fact]
        public void CrosswalkWaitsForGreenAndWalksWithoutAllocating()
        {
            var (graph, signals, crossing) = RedCrosswalk();
            var node = crossing.JunctionNodeId;
            var citizens = new CitizenSimulationV2(graph, signals);
            var walker = citizens.Spawn(crossing.From, crossing.To, 17);
            Assert.True(walker.IsValid);
            citizens.Step(1);
            citizens.SampleCitizenPose(walker, out var waiting, out _, out float phase);
            Assert.Equal(0, phase);
            Assert.Equal(0, Vec3.DistanceSq(waiting, graph.Sidewalks.Nodes[crossing.From].Position));
            for (int i = 0; i < 1000 && !signals.IsPedestrianCrosswalkGreen(node, crossing.RoadEdgeId); i++) signals.Step(.05f);
            Assert.True(signals.IsPedestrianCrosswalkGreen(node, crossing.RoadEdgeId));
            citizens.Step(.5f);
            citizens.SampleCitizenPose(walker, out var moving, out _, out _);
            Assert.InRange((moving - waiting).Length, .699f, .701f);
            for (int i = 0; i < 200; i++) citizens.Step(.001f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) citizens.Step(.001f);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            citizens.Step(20);
            citizens.SampleCitizenPose(walker, out var arrived, out _, out _);
            Assert.Equal(0, Vec3.DistanceSq(arrived, graph.Sidewalks.Nodes[crossing.To].Position));
        }

        [Fact]
        public void RoamingCitizensWalkContinuouslyAcrossSidewalksWithoutAllocating()
        {
            var roads = new RoadNetworkV2(512);
            var center = P(130, 130);
            var node = roads.AddNode(center, hasTrafficLight: false);
            Road(roads, node, center, P(40, 130));
            Road(roads, node, center, P(220, 130));
            Road(roads, node, center, P(130, 40));
            Road(roads, node, center, P(130, 220));
            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);
            var citizens = new CitizenSimulationV2(graph, signals);

            SidewalkEdge startEdge = null;
            foreach (var edge in graph.Sidewalks.Edges)
                if (!edge.IsCrosswalk && !edge.IsFillet && edge.Length >= 8f) { startEdge = edge; break; }
            Assert.NotNull(startEdge);

            var id = citizens.SpawnRoaming(startEdge.From, startEdge.To, 3);
            Assert.True(id.IsValid);

            // Warm up before allocation measurement.
            signals.Step(0.1f);
            citizens.Step(0.1f);
            Assert.True(citizens.SampleCitizenPose(id, out var prevPos, out _, out _));

            // Walk long enough to finish the first edge and automatically pick multiple follow-up walks.
            float totalMoved = 0f;
            float lateMoved = 0f;
            bool allFinite = true;
            long allocBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int step = 0; step < 600; step++)
            {
                signals.Step(0.1f);
                citizens.Step(0.1f);
                if (!citizens.SampleCitizenPose(id, out var curPos, out var fwd, out float phase) ||
                    !float.IsFinite(curPos.X + curPos.Y + curPos.Z + fwd.X + fwd.Y + fwd.Z + phase))
                {
                    allFinite = false;
                    break;
                }
                float d = (curPos - prevPos).Length;
                totalMoved += d;
                if (step >= 350) lateMoved += d;
                prevPos = curPos;
            }
            long allocBytes = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            Assert.True(allFinite);
            Assert.Equal(0, allocBytes);
            Assert.True(totalMoved > startEdge.Length + 30f,
                $"Roaming citizen should continue walking well past the initial edge ({startEdge.Length:F1}m), moved {totalMoved:F1}m.");
            Assert.True(lateMoved > 20f,
                $"Roaming citizen must remain actively walking later in the simulation (not frozen), moved only {lateMoved:F1}m in late window.");
        }

        [Fact]
        public void ReturningAtAnUnsignalledDeadEndDoesNotFreezeTheWalker()
        {
            var roads = new RoadNetworkV2(512);
            var start = P(40, 130);
            Road(roads, roads.AddNode(start), start, P(100, 130));
            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);
            var sim = new CitizenSimulationV2(graph, signals);
            var edge = graph.Sidewalks.Edges[0];
            var id = sim.SpawnRoaming(edge.From, edge.To, 0);
            for (int i = 0; i < 350; i++)
            {
                signals.Step(.1f);
                sim.Step(.1f);
                Assert.True(sim.WalkingSpeed(id) > 0);
            }
        }

        [Fact]
        public void EmptyCityDoesNotSeedRoamingWalkersAfterRoadRebuild()
        {
            var city = new City();
            var signals = new TrafficSignalSystemV2(city.Roads, city.Graph);
            var sim = new CitizenSimulationV2(city.Graph, signals) { BaseRoamingTarget = 0 };
            Assert.Equal(0, sim.TargetRoamingCount);
            sim.Step(.5f);
            Assert.Empty(sim.Citizens);
            sim.BaseRoamingTarget = 4;
            sim.Step(.5f);
            Assert.NotEmpty(sim.Citizens);
            sim.BaseRoamingTarget = 0;
            sim.Step(.1f);
            Assert.Empty(sim.Citizens);
        }

        [Fact]
        public void AppearanceSelectionPreservesRoamingAndTransitWalks()
        {
            var city = new City();
            var baselineSignals = new TrafficSignalSystemV2(city.Roads, city.Graph);
            var styledSignals = new TrafficSignalSystemV2(city.Roads, city.Graph);
            var baseline = new CitizenSimulationV2(city.Graph, baselineSignals) { BaseRoamingTarget = 4 };
            var styled = new CitizenSimulationV2(city.Graph, styledSignals)
            {
                BaseRoamingTarget = 4,
                SelectAppearance = (_, _, _, roaming) => roaming ? (byte)25 : (byte)20
            };
            var edge = city.Graph.Sidewalks.Edges[0];
            var stopPosition = city.Graph.Sidewalks.Nodes[edge.To].Position;
            var stopId = new EntityId(0, 1);
            var facing = new Vec3(0, 0, 1);
            foreach (var sim in new[] { baseline, styled })
            {
                Assert.True(sim.SpawnRoaming(edge.From, edge.To, 3).IsValid);
                Assert.True(sim.SpawnToTransitStop(edge.From, edge.To, stopId, stopPosition, facing, 4).IsValid);
                Assert.True(sim.SpawnAlightingWalker(edge.To, 5).IsValid);
            }
            Assert.Equal(3, baseline.GetArchetype(baseline.Citizens[0]));
            Assert.Equal(25, styled.GetArchetype(styled.Citizens[0]));
            Assert.Equal(20, styled.GetArchetype(styled.Citizens[1]));
            Assert.Equal(20, styled.GetArchetype(styled.Citizens[2]));

            for (int step = 0; step < 360; step++)
            {
                baselineSignals.Step(.5f);
                styledSignals.Step(.5f);
                baseline.Step(.5f);
                styled.Step(.5f);
                Assert.Equal(baseline.Citizens.Count, styled.Citizens.Count);
                for (int i = 0; i < baseline.Citizens.Count; i++)
                {
                    var id = baseline.Citizens[i];
                    Assert.Equal(id, styled.Citizens[i]);
                    bool visible = baseline.SampleCitizenPose(id, out var position, out var forward, out float phase);
                    Assert.Equal(visible, styled.SampleCitizenPose(id, out var otherPosition, out var otherForward, out float otherPhase));
                    Assert.Equal((position, forward, phase), (otherPosition, otherForward, otherPhase));
                }
            }
        }

        [Fact]
        public void ConcaveParkVisitReturnsToGateSidewalk()
        {
            var city = new City();
            var signals = new TrafficSignalSystemV2(city.Roads, city.Graph);
            var citizens = new CitizenSimulationV2(city.Graph, signals);
            float frontage = 90 + RoadProfile.Get(RoadKind.Street).HalfWidth + .5f;
            var polygon = new[] { new Vec2(20, frontage), new Vec2(44, frontage), new Vec2(44, 105),
                new Vec2(30, 105), new Vec2(30, 118), new Vec2(20, 118) };
            Assert.True(city.Buildings.TryPlaceCustomPark(polygon, out var placement));
            Assert.True(city.Buildings.TryGet(placement.BuildingId, out var park));
            int entrance = -1;
            for (int i = 0; i < city.Graph.Sidewalks.Nodes.Count; i++)
                if (city.Graph.Sidewalks.Nodes[i].Position.X < 21 && city.Graph.Sidewalks.Nodes[i].Position.Z > 90) entrance = i;
            Assert.True(entrance >= 0);
            var gate = P(21, frontage);
            Assert.False(citizens.VisitPark(entrance, park, gate, new[] { P(38, 111) }, 0).IsValid);
            var id = citizens.VisitPark(entrance, park, gate, new[] { P(24, 101), P(24, 114) }, 0);
            Assert.True(id.IsValid);
            citizens.Step(8);
            citizens.SampleCitizenPose(id, out var inside, out _, out _);
            Assert.True(Geometry2D.PointInPolygon(Xz(inside), polygon));
            citizens.Step(100);
            citizens.SampleCitizenPose(id, out var returned, out _, out _);
            Assert.Equal(0, Vec3.DistanceSq(returned, city.Graph.Sidewalks.Nodes[entrance].Position));
        }

        [Fact]
        public void RailConsistCrossesReversedCurveWithStableBogieAndCouplerSpacing()
        {
            var rail = new RailNetworkV2();
            var a = P(25, 50); var b = P(110, 75); var c = P(205, 75);
            var start = rail.AddNode(a); var mid = rail.AddNode(b); var end = rail.AddNode(c);
            rail.AddEdge(mid, start, new CubicBezier3D(b, P(80, 75), P(60, 50), a));
            rail.AddEdge(mid, end, CubicBezier3D.Line(b, c));
            var id = rail.DispatchTrain(start, end, 4, 16, true);
            Assert.True(id.IsValid);
            for (int i = 0; i < 100; i++) rail.StepTrains(.001f);
            Action measured = () => { for (int i = 0; i < 500; i++) rail.StepTrains(.001f); };
            Assert.Equal(0, AllocationProbe.Measure(measured));
            for (int i = 0; i < 110; i++)
            {
                rail.StepTrains(.1f);
                Vec3 last = default;
                for (int j = 0; j < 4; j++)
                {
                    Assert.True(rail.SampleCar(id, j, out var front, out var rear, out var coupler, out var trailing));
                    Assert.InRange(Math.Abs((front - rear).Length - RailNetworkV2.BogieSpacing), 0, .0099f);
                    if (j > 0) Assert.InRange((last - coupler).Length, 0, .0099f);
                    last = trailing;
                }
            }
            Assert.True(rail.HasArrived(id));
        }

        [Fact]
        public void FarmShipmentDeliversThroughEachBuildingInOrder()
        {
            var city = new City();
            var farm = city.Place(BuildingModel.RiceFarm, 55);
            var warehouse = city.Place(BuildingModel.FarmWarehouse, 115);
            var mill = city.Place(BuildingModel.RiceMill, 175);
            var market = city.Place(BuildingModel.Market, 240);
            var logistics = new FarmLogisticsV2(city.Buildings, city.Graph, city.Vehicles);
            var shipment = logistics.Ship(farm.Id, warehouse.Id, mill.Id, market.Id, 32);
            Assert.NotNull(shipment);
            var destinations = new[] { warehouse.Access, mill.Access, market.Access };
            int legs = 0;
            EntityId original = default;
            for (int i = 0; i < 3000 && logistics.PendingCount > 0; i++)
            {
                city.TickVehicles();
                if (shipment.Truck.IsValid)
                {
                    if (!original.IsValid) original = shipment.Truck;
                    Assert.Equal(original, shipment.Truck);
                }
                if (!shipment.Delivered && city.Vehicles.TryGetVehicle(shipment.Truck, out var truck) && !truck.Active)
                {
                    var lane = city.Graph.EdgeLanes[truck.CurrentLane.Index];
                    Assert.Equal(destinations[legs].EdgeId, lane.EdgeId);
                    Assert.InRange(Math.Abs(lane.Geometry.DistanceAtReference(destinations[legs].Distance) - truck.Distance), 0, .001f);
                }
                logistics.Step();
                Assert.InRange(shipment.CompletedLegs - legs, 0, 1);
                legs = shipment.CompletedLegs;
            }
            Assert.Equal(3, legs);
            Assert.Equal(32, shipment.Units);
            Assert.Equal(0, city.Vehicles.Count);
        }

        [Fact]
        public void FarmHarvestDispatchWaitsForChainAndDeliversOnce()
        {
            var city = new City();
            var farm = city.Place(BuildingModel.RiceFarm, 55);
            city.Place(BuildingModel.FarmWarehouse, 115);
            city.Place(BuildingModel.RiceMill, 175);
            var logistics = new FarmLogisticsV2(city.Buildings, city.Graph, city.Vehicles);
            Assert.Equal(0, logistics.DispatchHarvest());
            city.Place(BuildingModel.Market, 240);
            Assert.Equal(1, logistics.DispatchHarvest());
            Assert.Equal(0, logistics.DispatchHarvest());
            Assert.Equal(1, logistics.PendingCount);
            for (int i = 0; i < 3000 && logistics.PendingCount > 0; i++)
            {
                city.TickVehicles();
                logistics.Step();
            }
            Assert.Equal(1, logistics.DeliveredShipments);
            Assert.Equal(FarmLogisticsV2.UnitsPerHarvest, logistics.DeliveredUnits);
            Assert.Equal(0, logistics.PendingCount);
            Assert.True(city.Buildings.TryGet(farm.Id, out _));
        }

        [Fact]
        public void FactoryExportsByRailAndByWater()
        {
            var city = new City();
            var factory = city.Place(BuildingModel.Factory, 40);
            var station = city.Place(BuildingModel.RailStation, 120);
            var rail = new RailNetworkV2(512);
            var start = rail.AddNode(P(120, 130)); var end = rail.AddNode(P(400, 130));
            rail.AddEdge(start, end, CubicBezier3D.Line(P(120, 130), P(400, 130)));
            var freight = new FreightLogisticsV2(city.Buildings, city.Graph, city.Vehicles, rail);
            var train = freight.Ship(factory.Id, new RailStationAccess { BuildingId = station.Id, RailNodeId = start, Road = station.Access }, end, 20);
            for (int x = 0; x < city.Map.VertexResolution; x++)
                for (int z = 33; z < city.Map.VertexResolution; z++) city.Map.SetHeight(x * city.Map.VertexResolution + z, -4);
            Assert.Null(HarborDockV2.Place(city.Map, station.Access, new Vec2(130, 118), new Vec2(130, 120), new Vec2(130, 240)));
            var dock = HarborDockV2.Place(city.Map, station.Access, new Vec2(130, 118), new Vec2(130, 140), new Vec2(130, 240));
            Assert.NotNull(dock);
            var ship = freight.Ship(factory.Id, dock, 50);
            var ferry = freight.SailFerry(dock, HarborDockV2.Place(city.Map, station.Access, new Vec2(180, 118),
                new Vec2(180, 140), new Vec2(180, 240)));
            Assert.NotNull(ferry);
            Assert.NotNull(train);
            Assert.NotNull(ship);
            for (int i = 0; i < 2500 && (!train.Exported || !ship.Exported || !ferry.Exported || !train.Returned || !ship.Returned); i++)
            {
                city.TickVehicles();
                rail.StepTrains(.1f);
                freight.Step(.1f);
            }
            Assert.True(train.Exported && train.Loaded && train.Train.IsValid);
            Assert.True(ship.Exported && ship.Loaded && ferry.Exported);
            Assert.Equal(0, Vec3.DistanceSq(dock.Offshore, ship.VesselPosition));
            Assert.Empty(rail.Trains);
            Assert.True(train.Returned && ship.Returned);
            Assert.Equal(0, city.Vehicles.Count);
        }

        [Fact]
        public void FactoryAutomaticallyExportsThroughAConnectedEdgeRailStation()
        {
            var city = new City();
            var factory = city.Place(BuildingModel.Factory, 40);
            var station = city.Place(BuildingModel.RailStation, 120);
            city.Buildings.GetSimulationRef(station.Id).FreightStation = true;
            var rail = new RailNetworkV2(512);
            var start = rail.AddNode(P(120, 130));
            var isolated = rail.AddNode(P(512, 20));
            var exit = rail.AddNode(P(512, 130));
            rail.AddEdge(start, exit, CubicBezier3D.Line(P(120, 130), P(512, 130)));
            var freight = new FreightLogisticsV2(city.Buildings, city.Graph, city.Vehicles, rail)
                { StationNode = id => id == station.Id ? start : default };
            Assert.Equal(1, freight.DispatchCargo());
            var job = Assert.Single(freight.Active);
            Assert.Equal(factory.Id, job.Factory);
            Assert.Equal(exit, job.RailExit);
            Assert.NotEqual(isolated, job.RailExit);
            Assert.Equal(0, freight.DispatchCargo());
            for (int i = 0; i < 2500 && freight.Active.Count > 0; i++)
            {
                city.TickVehicles();
                rail.StepTrains(.1f);
                freight.Step(.1f);
            }
            Assert.True(job.Exported && job.Returned);
            Assert.Equal(job.Units, freight.ExportedUnits);
        }

        [Fact]
        public void WasteTruckCollectsNearbyStopsAndReturnsToItsOwnFacility()
        {
            var city = new City(longWasteRoute: true);
            var depot = city.Place(BuildingModel.Landfill, 148);
            float gate = depot.Access.RoadPoint.X;
            city.Place(BuildingModel.RowHouse, gate - 35, 75);
            city.Place(BuildingModel.RowHouse, gate + 35, 75);
            city.Place(BuildingModel.RowHouse, gate + 1550, 75);
            var waste = new WasteCollectionV2(city.Buildings, city.Graph, city.Vehicles);
            waste.Step(.1f);
            Assert.InRange(waste.Deployed(depot.Id), 1, city.Buildings.MaxVehicles(depot.Id));
            int delivered = 0;
            for (int i = 0; i < 180 && delivered < 2; i++)
            {
                city.TickVehicles();
                waste.Step(.1f);
                delivered = waste.DeliveredLoads;
            }
            Assert.Equal(2, delivered);
        }

        [Theory]
        [InlineData(BuildingModel.Landfill)]
        [InlineData(BuildingModel.Incinerator)]
        [InlineData(BuildingModel.RecyclingCentre)]
        public void WasteFacilitiesDoNotAddTheirOwnDemandOrReportMissingCollection(BuildingModel model)
        {
            var city = new City();
            var depot = city.Place(model, 148);
            var service = new ServiceCoverageV2();
            service.Refresh(city.Buildings);
            Assert.Equal(0, service.GarbageProduced);
            Assert.Equal(0, service.GarbageCollected);
            var state = city.Buildings.GetSimulationRef(depot.Id);
            Assert.True(ServiceCoverageV2.HasGarbageService(in state));
            Assert.Equal(CoverageV2.None, state.Coverage & CoverageV2.Garbage);
        }

        [Theory]
        [InlineData(100, 1475, 1550)]
        [InlineData(50, 725, 800)]
        [InlineData(0, 725, 800)]
        public void WasteCoverageReachesHomesByTheirRoadGates(int funding, int nearDistance, int farDistance)
        {
            var city = new City(longWasteRoute: true);
            var depot = city.Place(BuildingModel.Landfill, 148);
            float gateX = depot.Access.RoadPoint.X;
            var near = city.Place(BuildingModel.RowHouse, gateX + nearDistance, 75);
            var far = city.Place(BuildingModel.RowHouse, gateX + farDistance, 75);
            city.Buildings.SetServiceEfficiencyPercent(BudgetService.Garbage, funding);
            foreach (var building in new[] { depot, near, far })
            {
                ref var state = ref city.Buildings.GetSimulationRef(building.Id);
                state.Powered = true;
                state.NetworkId = 1;
                if (state.Type == CellType.Residential) state.ResidentCount = 12;
            }

            var service = new ServiceCoverageV2();
            service.Refresh(city.Buildings);
            Assert.True((city.Buildings.GetSimulationRef(near.Id).Coverage & CoverageV2.Garbage) != 0,
                $"Expected coverage from gate at {depot.Access.Distance:F1} m to {near.Access.Distance:F1} m on its road.");
            Assert.Equal(CoverageV2.None, city.Buildings.GetSimulationRef(far.Id).Coverage & CoverageV2.Garbage);
        }

        [Theory]
        [InlineData(100, 42, 1550)]
        [InlineData(0, 16, 800)]
        public void WasteTruckDispatchesToAnInRangeGateEvenWithLowEfficiency(int efficiency, int nearDistance, int farDistance)
        {
            var city = new City(longWasteRoute: true);
            var depot = city.Place(BuildingModel.Landfill, 148);
            float gateX = depot.Access.RoadPoint.X;
            var near = city.Place(BuildingModel.RowHouse, gateX - nearDistance, 75);
            city.Place(BuildingModel.RowHouse, gateX + farDistance, 75);
            if (efficiency == 0)
            {
                city.Buildings.ApplyOperatingResult(-city.Buildings.Money - 1);
                Assert.True(city.Buildings.Money < 0);
            }
            city.Buildings.SetServiceEfficiencyPercent(BudgetService.Garbage, efficiency);
            var waste = new WasteCollectionV2(city.Buildings, city.Graph, city.Vehicles);

            for (int i = 0; i < 3; i++) waste.Step(.1f);
            Assert.True(waste.Deployed(depot.Id) == 1,
                $"Expected a truck from gate at {depot.Access.Distance:F1} m to {near.Access.Distance:F1} m on its road.");
            for (int i = 0; i < 200 && waste.DeliveredLoads < 1; i++)
            {
                city.TickVehicles();
                waste.Step(.1f);
            }
            Assert.Equal(1, waste.DeliveredLoads);
        }

        [Theory]
        [InlineData(EmergencyServiceV2.Fire, BuildingModel.FireStation)]
        [InlineData(EmergencyServiceV2.Medical, BuildingModel.Hospital)]
        [InlineData(EmergencyServiceV2.Police, BuildingModel.PoliceStation)]
        public void HelicopterRequiresAnUpgradedMatchingStationAndADistantOrBlockedCall(EmergencyServiceV2 service, BuildingModel model)
        {
            var city = new City();
            var station = city.Place(model, 148);
            var close = city.Place(BuildingModel.RowHouse, 229);
            var far = city.Place(BuildingModel.RowHouse, 429);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            Assert.False(dispatch.HelicopterStation(service, far.Id, null).IsValid);
            Assert.True(city.Buildings.TryUpgradeRoof(station.Id, out var undo, out _));
            var ground = dispatch.Dispatch(service, close.Id);
            Assert.NotNull(ground);
            Assert.False(dispatch.HelicopterStation(service, close.Id, ground).IsValid);
            Assert.Equal(station.Id, dispatch.HelicopterStation(service, far.Id, dispatch.Dispatch(service, far.Id)));
            Assert.Equal(station.Id, dispatch.HelicopterStation(service, close.Id, null));
            Assert.True(undo());
            Assert.False(dispatch.HelicopterStation(service, close.Id, null).IsValid);
        }

        [Fact]
        public void HighlandRiverSupportsPortMarinaAndRealExportAndFerryCourses()
        {
            var terrain = ContinuousHeightmap.FromMapSpec(new MapSpec(MapStyle.HighlandValley, 295));
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 1000000);
            var cargo = PlaceBank(BuildingModel.CargoPort, 930, 1);
            var near = PlaceBank(BuildingModel.FerryTerminal, 1040, 1);
            var far = PlaceBank(BuildingModel.FerryTerminal, 1040, -1);
            var marina = PlaceBank(BuildingModel.Marina, 1130, -1);
            Assert.True(roads.TryGetEdge(cargo.Access.EdgeId, out var frontage));
            var factoryCenter = new Vec2(frontage.Curve.P0.X + 14, cargo.Position.Z + 26);
            Assert.True(buildings.TryPlaceManual(BuildingModel.Factory, factoryCenter, 0, 1, out _));

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var vehicles = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var freight = new FreightLogisticsV2(buildings, lanes, vehicles, new RailNetworkV2(terrain.WorldSize));
            var export = HarborDockV2.FromTerminal(buildings, cargo.Id);
            Assert.NotNull(export);
            Assert.True(export.ExportGate.X == 0 || export.ExportGate.X == terrain.WorldSize ||
                export.ExportGate.Z == 0 || export.ExportGate.Z == terrain.WorldSize);
            Assert.InRange(Vec3.Distance(export.Offshore, export.ExportGate), 630, 665);
            Assert.True(export.ExportCourse.Length > 2);
            Assert.Equal(1, freight.DispatchCargo());
            var shipment = Assert.Single(freight.Active);
            Assert.Equal(0f, shipment.HorizonFade);
            float previousFade = 0f;
            bool fadedInOutside = false, fadedOutOutside = false;
            var ferry = freight.SailFerry(HarborDockV2.FromTerminal(buildings, near.Id), HarborDockV2.FromTerminal(buildings, far.Id));
            Assert.NotNull(freight.SailFerry(HarborDockV2.FromTerminal(buildings, far.Id), HarborDockV2.FromTerminal(buildings, marina.Id)));
            Assert.NotNull(ferry);
            for (int i = 0; i < 800 && (!shipment.Exported || !ferry.Exported); i++)
            {
                vehicles.Step(1);
                freight.Step(1);
                if (shipment.IsOnWater)
                {
                    var position = shipment.VesselPosition;
                    float x = Math.Clamp(position.X, 0, terrain.WorldSize);
                    float z = Math.Clamp(position.Z, 0, terrain.WorldSize);
                    float floor = terrain.SampleHeight(x, z);
                    float bed = MapGenerator.OutsideHeight(terrain.SourceMap, position.X, position.Z, floor);
                    Assert.True(-bed >= HarborDockV2.NavigationDepth - .01f, $"Vessel left channel at {position.X},{position.Z}: {bed}");
                    float fade = shipment.HorizonFade;
                    if (position.X == x && position.Z == z)
                        Assert.Equal(1f, fade);
                    else if (shipment.Phase == VesselVoyagePhase.Approaching)
                    {
                        Assert.True(fade >= previousFade - .0001f);
                        fadedInOutside |= fade > 0f && fade < 1f;
                    }
                    else if (shipment.Phase == VesselVoyagePhase.Departing)
                    {
                        Assert.True(fade <= previousFade + .0001f);
                        fadedOutOutside |= fade > 0f && fade < 1f;
                    }
                    previousFade = fade;
                }
            }
            Assert.True(shipment.Exported && ferry.Exported);
            Assert.True(fadedInOutside && fadedOutOutside);
            Assert.Equal(0f, shipment.HorizonFade);
            Assert.Equal(export.Offshore, shipment.VesselPosition);
            Assert.Equal(CityBuildRules.ContainerShipCapacity, freight.ExportedUnits);
            var reverse = freight.SailFerry(HarborDockV2.FromTerminal(buildings, far.Id), HarborDockV2.FromTerminal(buildings, near.Id));
            Assert.NotNull(reverse);
            freight.Step(120);
            Assert.True(reverse.Exported);

            // A change elsewhere on the river must not redo the same export search.
            Assert.True(buildings.RemoveBuilding(marina.Id));
            Assert.Equal(1, freight.DispatchCargo());
            var repeat = Assert.Single(freight.Active);
            Assert.Equal(export.ExportCourse, repeat.Course);
            Assert.Same(shipment.Course, repeat.Course);

            for (int i = 0; i < 800 && freight.Active.Count != 0; i++)
            {
                vehicles.Step(1);
                freight.Step(1);
            }
            Assert.Empty(freight.Active);
            Assert.True(terrain.AddWaterSource(32, 32, terrain.SampleHeight(32, 32) + 1, 8) >= 0);
            Assert.True(buildings.RemoveBuilding(near.Id));
            Assert.Equal(1, freight.DispatchCargo());
            var revalidated = Assert.Single(freight.Active);
            Assert.NotSame(repeat.Course, revalidated.Course);
            Assert.Equal(HarborDockV2.FromTerminal(buildings, cargo.Id).ExportCourse, revalidated.Course);

            BuildingEntity PlaceBank(BuildingModel model, float z, int side)
            {
                float bank = 0;
                for (int x = 850 + RiverShift; x <= 1200 + RiverShift; x += 2)
                    if (terrain.WaterDepth(x, z) >= 3.5f && (bank == 0 || side > 0)) bank = x;
                Assert.True(bank > 0);
                for (int d = 22; d <= 56; d += 2)
                {
                    float x = bank + side * d;
                    var a = new Vec3(x, terrain.SampleHeight(x, z - 18), z - 18);
                    var b = new Vec3(x, terrain.SampleHeight(x, z + 41), z + 41);
                    var edge = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
                    if (buildings.TryPlaceManual(model, new Vec2(x - side * 11, z), 0, 1, out var receipt) &&
                        buildings.TryGet(receipt.BuildingId, out var building) && building.Access.EdgeId == edge) return building;
                    if (receipt != null) receipt.Undo();
                    roads.RemoveEdge(edge);
                }
                throw new InvalidOperationException($"No bank frontage for {model} at {z}, side {side}.");
            }
        }

        [Fact]
        public void FerryRouteRunsBothWaysAndStopsWhenWaterwayCloses()
        {
            var city = new City();
            EntityId Terminal(float x)
            {
                var b = city.Place(BuildingModel.RailStation, x);
                Assert.True(b.Access.IsValid);
                var id = new EntityId(100 + (int)x, 1);
                city.Buildings.RestoreBuilding(new BuildingEntity
                {
                    Id = id, Model = BuildingModel.FerryTerminal, Width = 12, Depth = 12,
                    Position = P(x, 116), Access = b.Access,
                    Footprint = Obb2D.FromAngle(new Vec2(x, 116), 6, 6, 0)
                });
                return id;
            }

            var first = Terminal(130);
            var last = Terminal(180);
            var transit = new TransitSystemV2(null, null);
            Assert.True(transit.TryCreateRoute(TransitModeV2.Ferry, new[] { new SavedId(first), new SavedId(last) },
                "Tuyến phà", out _));
            var freight = new FreightLogisticsV2(city.Buildings, city.Graph, city.Vehicles, new RailNetworkV2(512));
            freight.ServeFerryRoutes(transit);
            freight.Step(1);
            Assert.Empty(freight.Active);

            for (int x = 0; x < city.Map.VertexResolution; x++)
                for (int z = 33; z < city.Map.VertexResolution; z++)
                    city.Map.SetHeight(x * city.Map.VertexResolution + z, -4);

            freight.Step(1);
            var outbound = Assert.Single(freight.Active);
            Assert.True(outbound.IsFerry);
            Assert.True(outbound.VesselForward.X > .9f);
            freight.Step(10);
            Assert.True(outbound.Exported);
            freight.Step(1);
            var inbound = Assert.Single(freight.Active);
            Assert.Same(outbound, inbound);
            Assert.True(inbound.VesselForward.X < -.9f);
            freight.Step(.1f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++) freight.Step(1);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
            for (int z = 33; z < city.Map.VertexResolution; z++)
                city.Map.SetHeight(39 * city.Map.VertexResolution + z, 4);
            freight.Step(1);
            Assert.Empty(freight.Active);
        }

        [Theory]
        [InlineData(EmergencyServiceV2.Fire, BuildingModel.FireStation)]
        [InlineData(EmergencyServiceV2.Medical, BuildingModel.Hospital)]
        [InlineData(EmergencyServiceV2.Police, BuildingModel.PoliceStation)]
        public void EmergencyReturnsToItsReachableNearestGarage(EmergencyServiceV2 service, BuildingModel model)
        {
            var city = new City();
            city.Place(model, 45);
            var station = city.Place(model, 148);
            var incident = city.Place(BuildingModel.Factory, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(service, incident.Id);
            Assert.NotNull(call);
            Assert.Equal(station.Id, call.Station);
            Assert.True(dispatch.TryGetHelicopterTarget(incident.Id, out var target));
            Assert.Equal(incident.Position.Y + incident.Height, target.Roof.Y);
            for (int i = 0; i < 2500 && !call.Returned; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(call.Resolved && call.Returned);
            Assert.False(city.Vehicles.TryGetVehicle(call.Vehicle, out _));
        }

        private static EntityId EdgeAt(City city, float x)
        {
            var hits = new List<EntityId>();
            city.Roads.QueryEdgesInRadius(new Vec2(x, 90), 1, hits);
            return Assert.Single(hits);
        }

        private static VehicleSimulationV2 RebuildFleet(City city, EmergencyDispatchV2 dispatch)
        {
            city.Graph.Build(city.Roads, city.Map);
            var vehicles = new VehicleSimulationV2(city.Roads, city.Graph, new TrafficSignalSystemV2(city.Roads, city.Graph));
            dispatch.Rebind(city.Graph, vehicles);
            return vehicles;
        }

        [Fact]
        public void EmergencyStationSendsUpToItsFleetSize()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            Assert.Equal(3, dispatch.FleetSize(station.Id));
            for (int i = 0; i < dispatch.FleetSize(station.Id); i++)
            {
                Assert.NotNull(dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id));
                for (int t = 0; t < 30; t++) { city.TickVehicles(); dispatch.Step(.1f); }
            }
            Assert.Equal(3, dispatch.Deployed(station.Id));
            Assert.Null(dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id));
        }

        [Fact]
        public void GaragesAndTheRoofUpgradeEnlargeTheDispatchedFleet()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            Assert.True(city.Buildings.TryAttachExtension(station.Id, "T", BuildingExtensionKind.Garage, out _));
            Assert.True(city.Buildings.TryAttachExtension(station.Id, "P", BuildingExtensionKind.Garage, out _));
            int fleet = city.Buildings.FleetLimits.MaxVehicles(station.Id);
            Assert.Equal(7, fleet);
            var incident = city.Place(BuildingModel.RowHouse, 300);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            Assert.Equal(fleet, dispatch.FleetSize(station.Id));
            for (int i = 0; i < fleet; i++)
            {
                Assert.NotNull(dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id));
                for (int t = 0; t < 30; t++) { city.TickVehicles(); dispatch.Step(.1f); }
            }
            Assert.Equal(fleet, dispatch.Deployed(station.Id));
            Assert.Null(dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id));
        }

        [Fact]
        public void ADemolishedStationsUnitsOnlyMoveToAStationWithRoom()
        {
            var city = new City();
            var small = city.Place(BuildingModel.FireStationSmall, 60);
            var big = city.Place(BuildingModel.FireStation, 250);
            var incident = city.Place(BuildingModel.RowHouse, 330);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            for (int i = 0; i < 3; i++)
            {
                var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
                Assert.Equal(big.Id, call.Station);
                for (int t = 0; t < 30; t++) { city.TickVehicles(); dispatch.Step(.1f); }
            }
            Assert.True(city.Buildings.TryRemoveBuilding(big.Id, out _, out _));
            dispatch.Step(.1f);
            Assert.Equal(dispatch.FleetSize(small.Id), dispatch.Deployed(small.Id));
            // This map has no gate to drive off through: the others give up and retire, the adopted unit drives home.
            for (int i = 0; i < 600; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.Equal(0, dispatch.ActiveResponses);
            Assert.Equal(0, city.Vehicles.Count);
        }

        [Fact]
        public void AnOrphanedUnitDrivesOffTheMapUnlessUndoRestoresItsStation()
        {
            var city = new City(gate: true);
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 300);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 600 && !call.OnScene; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(call.OnScene);

            Assert.True(city.Buildings.TryRemoveBuilding(station.Id, out var undo, out _));
            dispatch.Step(.1f);
            Assert.True(call.Leaving);
            Assert.True(undo());
            dispatch.Step(.1f);
            Assert.False(call.Leaving);
            Assert.Equal(1, dispatch.Deployed(station.Id));

            Assert.True(city.Buildings.TryRemoveBuilding(station.Id, out _, out _));
            bool droveOff = false;
            for (int i = 0; i < 3000 && dispatch.ActiveResponses > 0; i++)
            {
                city.TickVehicles();
                dispatch.Step(.1f);
                droveOff |= call.Leaving && !call.Waiting && !call.OnScene;
            }
            Assert.True(droveOff);
            Assert.Equal(0, dispatch.ActiveResponses);
            Assert.Equal(0, city.Vehicles.Count);
        }

        [Fact]
        public void TrimmedGateUsesTheNearEndInBothDirectionsWithoutChangingOrdinaryGates()
        {
            var roads = new RoadNetworkV2(512);
            var junction = roads.AddNode(P(200, 200));
            var edge = Road(roads, junction, P(200, 200), P(350, 200));
            Road(roads, junction, P(200, 200), P(50, 200));
            Road(roads, junction, P(200, 200), P(200, 350));
            var graph = new LaneGraph();
            graph.Build(roads);
            var vehicles = new VehicleSimulationV2(roads, graph, new TrafficSignalSystemV2(roads, graph));
            var trips = new AccessTrips(graph, vehicles);
            var gate = new RoadAccessPoint { EdgeId = edge, Distance = 1 };
            var stop = new RoadAccessPoint { EdgeId = edge, Distance = 100 };
            foreach (var lane in graph.EdgeLanes)
                if (lane.EdgeId == edge) Assert.Equal(-1f, lane.Geometry.DistanceAtReference(gate.Distance));
            gate.Distance = 151;
            Assert.False(trips.HasPatrolOrigin(gate));
            Assert.False(float.IsFinite(trips.Plan(gate, stop, VehicleRole.Emergency, out _, out _)));
            gate.Distance = 75;
            Assert.True(trips.HasPatrolOrigin(gate));
            Assert.True(float.IsFinite(trips.Plan(gate, stop, VehicleRole.Emergency, out float a, out float b)));
            var geometry = graph.EdgeLanes[Assert.Single(trips.Route).Index].Geometry;
            Assert.Equal(geometry.DistanceAtReference(gate.Distance), a);
            Assert.Equal(geometry.DistanceAtReference(stop.Distance), b);

            gate.Distance = 1;
            Assert.True(trips.HasPatrolOrigin(gate));
            foreach (var role in new[] { VehicleRole.Emergency, VehicleRole.Garbage, VehicleRole.Freight })
            {
                Assert.True(float.IsFinite(trips.Plan(gate, stop, role, out float start, out _)));
                Assert.Equal(2f, start);
                Assert.True(float.IsFinite(trips.Plan(stop, gate, role, out _, out float end)));
                Assert.Equal(graph.EdgeLanes[trips.Route[0].Index].Length - 2f, end);
            }
        }

        [Fact]
        public void TrimFallbackNeedsEnoughLaneAndAnExistingEdge()
        {
            var roads = new RoadNetworkV2(512);
            var node = roads.AddNode(P(50, 90));
            var edge = Road(roads, node, P(50, 90), P(51, 90));
            Road(roads, node, P(50, 90), P(10, 90));
            Road(roads, node, P(50, 90), P(50, 150));
            var graph = new LaneGraph();
            graph.Build(roads);
            var fleet = new VehicleSimulationV2(roads, graph, new TrafficSignalSystemV2(roads, graph));
            var trips = new AccessTrips(graph, fleet);
            var gate = new RoadAccessPoint { EdgeId = edge, Distance = 0 };
            Assert.False(trips.HasPatrolOrigin(gate));
            Assert.False(trips.Depart(gate, gate, VehicleRole.Emergency).IsValid);

            Assert.True(roads.RemoveEdge(edge));
            graph.Build(roads);
            fleet = new VehicleSimulationV2(roads, graph, new TrafficSignalSystemV2(roads, graph));
            trips = new AccessTrips(graph, fleet);
            Assert.False(trips.HasPatrolOrigin(gate));
            Assert.False(trips.Depart(gate, gate, VehicleRole.Emergency).IsValid);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void PoliceReachTheIncidentAndReturnWithEitherGateInTheTrim(bool stationInTrim)
        {
            var city = new City();
            var station = city.Place(BuildingModel.PoliceStation, 148);
            var incident = city.Place(BuildingModel.Factory, 229);
            Assert.True(city.Roads.TryGetEdge(station.Access.EdgeId, out var edge));
            Road(city.Roads, edge.StartNode, edge.Curve.P0, P(95, 20));
            city.Graph.Build(city.Roads, city.Map);
            var fleet = new VehicleSimulationV2(city.Roads, city.Graph, new TrafficSignalSystemV2(city.Roads, city.Graph));
            var gate = station.Access;
            gate.Distance = 1;
            city.Buildings.GetSimulationRef(stationInTrim ? station.Id : incident.Id).Access = gate;
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, fleet);
            var call = dispatch.Dispatch(EmergencyServiceV2.Police, incident.Id);
            Assert.NotNull(call);
            Assert.Equal(station.Id, call.Station);
            Assert.True(fleet.TryGetVehicle(call.Vehicle, out _));
            for (int i = 0; i < 2500 && !call.Returned; i++) { fleet.Step(.1f); dispatch.Step(.1f); }
            Assert.True(call.Resolved && call.Returned);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void CancellingAnEmergencyKeepsTheMovingPose(bool inJunction)
        {
            var city = new City();
            city.Place(BuildingModel.FireStation, 148);
            var site = city.Place(BuildingModel.RowHouse, 390);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, site.Id);
            var id = call.Vehicle;
            for (int i = 0; i < 500; i++)
            {
                city.TickVehicles();
                dispatch.Step(.1f);
                Assert.True(city.Vehicles.TryGetVehicle(id, out var before));
                if (before.CurrentLane.IsConnector != inJunction || before.Speed < 2) continue;
                dispatch.Cancel(EmergencyServiceV2.Fire, site.Id);
                Assert.True(city.Vehicles.TryGetVehicle(id, out var after));
                Assert.Equal(before.CurrentLane, after.CurrentLane);
                Assert.Equal(before.Distance, after.Distance);
                Assert.Equal(before.Speed, after.Speed);
                for (int j = 0; j < 1500 && !call.Returned; j++) { city.TickVehicles(); dispatch.Step(.1f); }
                Assert.True(call.Returned);
                return;
            }
            Assert.Fail("The fixture did not reach the required lane.");
        }

        [Fact]
        public void ReturningEngineTakesANearbyCallWithoutReopeningTheOldResponse()
        {
            var city = new City();
            city.Place(BuildingModel.FireStation, 148);
            var first = city.Place(BuildingModel.RowHouse, 390);
            var next = city.Place(BuildingModel.RowHouse, 250);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var old = dispatch.Dispatch(EmergencyServiceV2.Fire, first.Id);
            var id = old.Vehicle;
            for (int i = 0; i < 1000; i++)
            {
                city.TickVehicles();
                dispatch.Step(.1f);
                if (!old.Resolved || !city.Vehicles.TryGetVehicle(id, out var car) ||
                    !car.Active || car.PullingOver || car.CurrentLane.IsConnector || car.Speed < 5) continue;
                city.Vehicles.SampleVehiclePose(id, out var pos, out var direction, out _);
                if (direction.X >= 0 || pos.X > 335) continue;
                var call = dispatch.Dispatch(EmergencyServiceV2.Fire, next.Id);
                Assert.NotNull(call);
                Assert.Equal(id, call.Vehicle);
                Assert.NotSame(old, call);
                Assert.True(old.Resolved && old.Returned);
                Assert.Equal(first.Id, old.Incident);
                Assert.Single(dispatch.Capture());
                Assert.True(city.Vehicles.TryGetVehicle(id, out var after));
                Assert.Equal(car.Speed, after.Speed);
                Assert.Equal(car.CurrentLane, after.CurrentLane);
                Assert.Equal(car.Distance, after.Distance);
                for (int j = 0; j < 500 && !call.OnScene; j++) { city.TickVehicles(); dispatch.Step(.1f); }
                Assert.True(call.OnScene);
                return;
            }
            Assert.Fail("No returning engine passed the second site.");
        }

        [Fact]
        public void PolicePatrolWithAtMostHalfTheFleetAndAnswerCallsFirst()
        {
            var city = new City();
            var station = city.Place(BuildingModel.PoliceStation, 148);
            city.Place(BuildingModel.RowHouse, 200);
            city.Place(BuildingModel.RowHouse, 110);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            // Frozen traffic keeps every patrol out, so the cap is what stops more leaving.
            for (int i = 0; i < 900; i++) dispatch.Step(.1f);
            Assert.Equal(2, dispatch.Patrols(station.Id));
            Assert.Equal(2, city.Vehicles.Count);
            for (int i = 0; i < city.Vehicles.Count; i++) Assert.False(dispatch.SoundsSiren(city.Vehicles.GetVehicle(i).Id));

            var incident = city.Place(BuildingModel.RowHouse, 229);
            for (int i = 0; i < 300 && dispatch.Patrols(station.Id) == 0; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            int vehicles = city.Vehicles.Count;
            var call = dispatch.Dispatch(EmergencyServiceV2.Police, incident.Id);
            Assert.NotNull(call);
            Assert.False(call.Patrolling);
            Assert.Equal(vehicles, city.Vehicles.Count);
            Assert.True(dispatch.SoundsSiren(call.Vehicle));
            for (int i = 0; i < 600 && !call.OnScene; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(call.OnScene);
            Assert.False(dispatch.SoundsSiren(call.Vehicle));
        }

        [Theory]
        [InlineData(EmergencyServiceV2.Medical, BuildingModel.Hospital, true)]
        [InlineData(EmergencyServiceV2.Fire, BuildingModel.FireStation, false)]
        [InlineData(EmergencyServiceV2.Police, BuildingModel.PoliceStation, false)]
        public void OnlyPatientTransportKeepsPriorityOnTheWayBack(EmergencyServiceV2 service, BuildingModel model, bool priority)
        {
            var city = new City();
            city.Place(model, 148);
            var incident = city.Place(BuildingModel.Factory, 300);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(service, incident.Id);
            Assert.True(dispatch.SoundsSiren(call.Vehicle));
            for (int i = 0; i < 1200 && !call.Resolved; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(call.Resolved && !call.Returned && !call.Waiting);
            Assert.Equal(priority, dispatch.SoundsSiren(call.Vehicle));
            var fleet = RebuildFleet(city, dispatch);
            Assert.Equal(priority, dispatch.SoundsSiren(call.Vehicle));
            var saved = dispatch.Capture();
            var fresh = new VehicleSimulationV2(city.Roads, city.Graph, new TrafficSignalSystemV2(city.Roads, city.Graph));
            var loaded = new EmergencyDispatchV2(city.Buildings, city.Graph, fresh);
            loaded.Restore(saved);
            Assert.Equal(priority, loaded.SoundsSiren(fresh.GetVehicle(0).Id));
        }

        [Fact]
        public void AUnitOnACallSurvivesASaveAndLoad()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 300);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 20; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.False(call.OnScene);
            var saved = dispatch.Capture();
            Assert.Single(saved);

            var vehicles = new VehicleSimulationV2(city.Roads, city.Graph, new TrafficSignalSystemV2(city.Roads, city.Graph));
            var loaded = new EmergencyDispatchV2(city.Buildings, city.Graph, vehicles);
            var broken = saved[0];
            broken.Service = 9;
            loaded.Restore(new[] { saved[0], broken });
            Assert.Equal(1, loaded.ActiveResponses);
            Assert.Equal(1, vehicles.Count);
            Assert.Equal(1, loaded.Deployed(station.Id));
            bool onScene = false;
            for (int i = 0; i < 3000 && loaded.ActiveResponses > 0; i++)
            {
                vehicles.Step(.1f);
                loaded.Step(.1f);
                var unit = loaded.Capture();
                onScene |= unit.Length == 1 && unit[0].Phase == 1 && unit[0].Target.Index == incident.Id.Index;
            }
            Assert.True(onScene);
            Assert.Equal(0, loaded.ActiveResponses);
            Assert.Equal(0, vehicles.Count);
        }

        [Fact]
        public void ZoneGrowthLeavesThePlayersUndoHistoryAlone()
        {
            var city = new City(zones: true);
            var station = city.Place(BuildingModel.FireStation, 148);
            Assert.True(city.Buildings.TryAttachExtension(station.Id, "P", BuildingExtensionKind.Garage, out var garage));
            city.Zones.FillEdgeSide(city.LastEdge, -1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(city.Zones.TryGetSlot(city.LastEdge, -1, 4, 0, out var frontage));
            Assert.True(city.Buildings.TryDevelop(frontage, out _));
            Assert.True(garage.Undo());
            Assert.True(garage.Redo());
        }

        [Fact]
        public void EmergencyUnitParksOnSceneAndTheSameVehicleDrivesHome()
        {
            var city = new City();
            city.Place(BuildingModel.PoliceStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Police, incident.Id);
            var vehicle = call.Vehicle;
            for (int i = 0; i < 600 && !call.OnScene; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(call.OnScene);
            Assert.True(city.Vehicles.TryGetVehicle(vehicle, out var parked) && parked.Parked);
            Assert.Equal(1, city.Vehicles.Count);
            for (int i = 0; i < 2500 && !call.Returned; i++)
            {
                city.TickVehicles();
                dispatch.Step(.1f);
                if (!call.Returned) Assert.Equal(vehicle, call.Vehicle);
            }
            Assert.True(call.Returned);
            Assert.False(city.Vehicles.TryGetVehicle(vehicle, out _));
        }

        [Fact]
        public void EmergencyUnitSurvivesALaneRebuildAndFinishesItsCall()
        {
            var city = new City();
            city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 20; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(city.Vehicles.SampleVehiclePose(call.Vehicle, out var before, out _, out _));
            city.Roads.AddEdge(city.Roads.AddNode(P(300, 300)), city.Roads.AddNode(P(400, 300)),
                CubicBezier3D.Line(P(300, 300), P(400, 300)), RoadKind.Street);
            var vehicles = RebuildFleet(city, dispatch);
            Assert.Equal(1, vehicles.Count);
            Assert.True(vehicles.SampleVehiclePose(call.Vehicle, out var after, out _, out _));
            Assert.True((Xz(after) - Xz(before)).Length < 4);
            bool seen = false;
            for (int i = 0; i < 2500 && !call.Returned; i++) { vehicles.Step(.1f); dispatch.Step(.1f); seen |= call.OnScene; }
            Assert.True(seen && call.Returned);
            Assert.Equal(0, vehicles.Count);
        }

        [Fact]
        public void PendingWildfireEngineCannotDepartAcrossACutRoad()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var first = dispatch.DispatchDisasterFire(incident.Id);
            Assert.NotNull(first);
            Assert.True(city.Roads.RemoveEdge(EdgeAt(city, 250)));
            var vehicles = RebuildFleet(city, dispatch);
            for (int i = 0; i < 150; i++)
            {
                vehicles.Step(.1f);
                dispatch.Step(.1f);
                Assert.Equal(1, dispatch.Deployed(station.Id));
            }
            Assert.True(first.Waiting);
            dispatch.Cancel(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 800; i++) { vehicles.Step(.1f); dispatch.Step(.1f); }
            Assert.True(first.Returned);
            Assert.Equal(0, dispatch.Deployed(station.Id));
        }

        [Fact]
        public void EmergencyUnitWaitsAtACutThenReturnsAndReportsWhy()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 10; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(city.Roads.RemoveEdge(EdgeAt(city, 250)));
            var vehicles = RebuildFleet(city, dispatch);
            Assert.True(call.Waiting && !call.Stranded);
            Assert.Equal(EmergencyFleetNotice.RouteCut, dispatch.Notice(station.Id));
            for (int i = 0; i < 150; i++) { vehicles.Step(.1f); dispatch.Step(.1f); }
            Assert.True(call.Waiting);
            for (int i = 0; i < 2500 && !call.Returned; i++) { vehicles.Step(.1f); dispatch.Step(.1f); Assert.False(call.OnScene); }
            Assert.True(call.Returned);
            Assert.Equal(EmergencyFleetNotice.None, dispatch.Notice(station.Id));
        }

        [Fact]
        public void EmergencyUnitIsStrandedWhenItsWayHomeIsCut()
        {
            var city = new City();
            var station = city.Place(BuildingModel.FireStation, 148);
            var incident = city.Place(BuildingModel.RowHouse, 229);
            var dispatch = new EmergencyDispatchV2(city.Buildings, city.Graph, city.Vehicles);
            var call = dispatch.Dispatch(EmergencyServiceV2.Fire, incident.Id);
            for (int i = 0; i < 600 && !call.OnScene; i++) { city.TickVehicles(); dispatch.Step(.1f); }
            Assert.True(city.Roads.RemoveEdge(EdgeAt(city, 150)));
            var vehicles = RebuildFleet(city, dispatch);
            Assert.True(call.OnScene);
            for (int i = 0; i < 200; i++) { vehicles.Step(.1f); dispatch.Step(.1f); }
            Assert.True(call.Stranded);
            Assert.Equal(EmergencyFleetNotice.ReturnCut, dispatch.Notice(station.Id));
            Assert.Equal(1, vehicles.Count);
        }

        [Fact]
        public void AudioSamplesLocalSourcesWithoutAllocatingWithCustomParks()
        {
            var city = new City();
            var factory = city.Place(BuildingModel.Factory, 60);
            Assert.True(city.Buildings.TryPlaceCustomPark(new[] { new Vec2(170, 98), new Vec2(184, 98),
                new Vec2(184, 124), new Vec2(170, 124) }, out _));
            city.Map.SetHeight(56 * city.Map.VertexResolution + 30, -2);
            using var audio = new AudioSamplerV2(city.Roads, city.Buildings);
            Assert.True(audio.Sample(Xz(factory.Position), 18).Industrial > .9f);
            var park = audio.Sample(new Vec2(177, 111), 18);
            Assert.True(park.Greenery > .9f);
            Assert.Equal(0, park.Industrial);
            Assert.Equal(0, audio.Sample(new Vec2(224, 120), 18).RiverMeters);
            for (int i = 0; i < 100; i++) audio.Sample(new Vec2(177, 111), 18);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) audio.Sample(new Vec2(177, 111), 18);
            Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        }
    }
}
