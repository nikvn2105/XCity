using System;
using System.Collections.Generic;
using System.Text.Json;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2StarterHighwayTests
    {
        private static readonly JsonSerializerOptions Fields = new JsonSerializerOptions { IncludeFields = true };
        private static string Encode(object value) => JsonSerializer.Serialize(value, value.GetType(), Fields);
        private static CitySnapshotV2 Decode(string json) => JsonSerializer.Deserialize<CitySnapshotV2>(json, Fields);

        private static List<RoadNode> GetMapGates(RoadNetworkV2 roads)
        {
            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            var gates = new List<RoadNode>();
            foreach (var id in ids)
                if (roads.TryGetNode(id, out var node) && node.IsMapGate)
                    gates.Add(node);
            return gates;
        }

        private static List<RoadEdge> GetAllEdges(RoadNetworkV2 roads)
        {
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            var edges = new List<RoadEdge>(ids.Count);
            foreach (var id in ids)
                if (roads.TryGetEdge(id, out var edge))
                    edges.Add(edge);
            return edges;
        }

        [Theory]
        [InlineData(MapStyle.RiverDelta, 151426)]
        [InlineData(MapStyle.CoastalBay, 4)]
        public void DiamondProvidesLevelApproachesBeforeBridge(MapStyle style, int seed)
        {
            var city = RestoredCityV2.Create(new MapSpec(style, seed, coastalProfiles: style == MapStyle.CoastalBay), 80000);
            var ids = new List<EntityId>();
            var links = new List<EntityId>();
            city.Roads.CopyNodeIds(ids);
            int terminals = 0;
            foreach (var id in ids)
            {
                city.Roads.GetConnectedEdges(id, links);
                if (links.Count != 4) continue;
                var g = JunctionSolver.SolveForRendering(city.Roads, id, city.Terrain);
                if (g.ThroughArmA < 0) continue;
                terminals++;
                int movements = 0;
                foreach (var turn in city.Lanes.Connectors)
                {
                    if (turn.NodeId != id || (turn.AllowedAgents & RoadLaneAgents.Car) == 0) continue;
                    var signals = new TrafficSignalSystemV2(city.Roads, city.Lanes);
                    var fleet = new VehicleSimulationV2(city.Roads, city.Lanes, signals);
                    var car = fleet.Spawn(VehicleRole.Car, new[] { turn.Incoming, turn.Id, turn.Outgoing });
                    Assert.True(car.IsValid);
                    bool passed = false;
                    for (int tick = 0; tick < 600; tick++)
                    {
                        signals.Step(.1f);
                        fleet.Step(.1f);
                        if (!fleet.TryGetVehicle(car, out var vehicle)) break;
                        if (vehicle.CurrentLane.Equals(turn.Outgoing)) { passed = true; break; }
                    }
                    Assert.True(passed, $"Failed to traverse connector {turn.Id.Index}");
                    movements++;
                }
                Assert.True(movements >= 4);
                foreach (var arm in g.Arms)
                    if (arm.Kind == RoadKind.Street)
                    {
                        Assert.True(city.Roads.TryGetEdge(arm.EdgeId, out var edge));
                        Assert.True(edge.Length >= 17.9f, $"Only {edge.Length} m at terminal");
                    }
                Assert.Contains(g.Fillets, arc => arc.RoadwayPoints.Length >= 6);
            }
            Assert.Equal(2, terminals);
        }

        [Fact]
        public void StarterDiamondApproachDeckClearsTheTerrainAcrossBothCarriageways()
        {
            var spec = new MapSpec(MapStyle.RiverDelta, 720461, generatorVersion: RealTerrainCatalog.Revision);
            var city = RestoredCityV2.Create(spec, 80000);
            var deck = Assert.Single(GetAllEdges(city.Roads).FindAll(edge =>
            {
                if (edge.Kind != RoadKind.Highway || edge.Elevation != RoadElevationMode.Elevated) return false;
                var edges = new List<EntityId>();
                city.Roads.GetConnectedEdges(edge.EndNode, edges);
                foreach (var id in edges)
                {
                    if (!city.Roads.TryGetEdge(id, out var stub) || stub.StartNode != edge.EndNode ||
                        stub.Kind != RoadKind.Highway || stub.Elevation != RoadElevationMode.Ground) continue;
                    if (JunctionSolver.Layout(city.Roads, stub.EndNode, forRendering: true).Kind == JunctionKind.HighwayTaper)
                        return true;
                }
                return false;
            }));

            var profile = RoadProfile.Get(deck);
            float burial = float.NegativeInfinity;
            Vec3 deepest = default;
            for (float distance = 0; distance <= 32; distance += .5f)
            {
                deck.Curve.SampleAtDistance(deck.Length - distance, out var center, out var tangent);
                var right = new Vec3(tangent.Z, 0, -tangent.X).Normalized;
                for (float offset = -profile.RoadwayHalfWidth; offset <= profile.RoadwayHalfWidth; offset += .5f)
                {
                    var p = center + right * offset;
                    float depth = city.Terrain.SampleHeight(p.X, p.Z) - p.Y;
                    if (depth <= burial) continue;
                    burial = depth;
                    deepest = p;
                }
            }
            Assert.True(burial <= .01f,
                $"Terrain rises {burial:F3} m above the deck at ({deepest.X:F2}, {deepest.Z:F2}).");
        }

        [Fact]
        public void StarterDiamondCrossStreetDeckClearsTerrainAtBothRampTerminals()
        {
            var spec = new MapSpec(MapStyle.RiverDelta, 720461, generatorVersion: RealTerrainCatalog.Revision);
            var city = RestoredCityV2.Create(spec, 80000);
            Assert.Equal(RealTerrainCatalog.Revision, city.Terrain.TerrainRevision);

            var landings = new List<(RoadEdge Deck, bool AtStart)>();
            foreach (var edge in GetAllEdges(city.Roads))
            {
                if (edge.Kind != RoadKind.Street || edge.Elevation != RoadElevationMode.Elevated) continue;
                FindLanding(edge, edge.StartNode, atStart: true);
                FindLanding(edge, edge.EndNode, atStart: false);
            }
            Assert.Equal(2, landings.Count);

            var failures = new List<string>();
            foreach (var (deck, atStart) in landings)
            {
                float halfWidth = RoadProfile.Get(deck).RoadwayHalfWidth;
                float burial = float.NegativeInfinity;
                Vec3 deepest = default;
                for (float distance = 0; distance <= 12; distance += .25f)
                {
                    deck.Curve.SampleAtDistance(atStart ? distance : deck.Length - distance, out var center, out var tangent);
                    var right = new Vec3(tangent.Z, 0, -tangent.X).Normalized;
                    for (int column = -16; column <= 16; column++)
                    {
                        var point = center + right * (halfWidth * column / 16);
                        float depth = city.Terrain.SampleHeight(point.X, point.Z) - point.Y;
                        if (depth <= burial) continue;
                        burial = depth;
                        deepest = point;
                    }
                }
                if (burial > .01f)
                    failures.Add($"Terrain rises {burial:F3} m above the street deck at ({deepest.X:F2}, {deepest.Z:F2}).");
            }
            Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));

            void FindLanding(RoadEdge deck, EntityId node, bool atStart)
            {
                foreach (var id in city.Roads.ConnectedEdges(node))
                {
                    if (!city.Roads.TryGetEdge(id, out var stub) || stub.Kind != RoadKind.Street ||
                        stub.Elevation != RoadElevationMode.Ground) continue;
                    var terminal = stub.StartNode == node ? stub.EndNode : stub.StartNode;
                    var layout = JunctionSolver.Layout(city.Roads, terminal, forRendering: true);
                    if (Array.FindAll(layout.Arms, arm => arm.Kind == RoadKind.HighwayRamp).Length == 2)
                        landings.Add((deck, atStart));
                }
            }
        }

        private static void AssertValidStarterHighway(RestoredCityV2 city, int expectedBudget)
        {
            Assert.Equal(expectedBudget, city.Economy.Money);
            Assert.Equal(0, city.Economy.CumulativeCapex);

            var gates = GetMapGates(city.Roads);
            var gate = Assert.Single(gates);
            float size = city.Terrain.WorldSize;
            bool onEdge = gate.Position.X <= 4f || gate.Position.X >= size - 4f ||
                gate.Position.Z <= 4f || gate.Position.Z >= size - 4f;
            Assert.True(onEdge, $"Gate not on map edge: ({gate.Position.X}, {gate.Position.Z})");

            var gateEdges = new List<EntityId>();
            city.Roads.GetConnectedEdges(gate.Id, gateEdges);
            var gateEdgeId = Assert.Single(gateEdges);
            Assert.True(city.Roads.TryGetEdge(gateEdgeId, out var gateEdge));
            Assert.Equal(RoadKind.Highway, gateEdge.Kind);

            var edges = GetAllEdges(city.Roads);
            int highways = 0, ramps = 0, streets = 0, groundStreets = 0;
            foreach (var edge in edges)
            {
                var profile = RoadProfile.Get(edge.Kind);
                Assert.True(edge.Curve.Length >= 1f);
                Assert.True(edge.Curve.MinHorizontalRadius() >= profile.MinTurnRadius - 0.1f,
                    $"{edge.Kind} radius {edge.Curve.MinHorizontalRadius()} < {profile.MinTurnRadius}");
                Assert.True(edge.Curve.MaxGrade() <= profile.MaxGrade + 0.002f,
                    $"{edge.Kind} grade {edge.Curve.MaxGrade()} > {profile.MaxGrade}");

                if (edge.Elevation == RoadElevationMode.Ground)
                {
                    for (int s = 0; s <= 8; s++)
                    {
                        var p = edge.Curve.Evaluate(s / 8f);
                        Assert.True(city.Terrain.IsLand(p.X, p.Z), $"Ground {edge.Kind} on water at ({p.X}, {p.Z})");
                    }
                }

                if (edge.Kind == RoadKind.Highway) highways++;
                else if (edge.Kind == RoadKind.HighwayRamp) ramps++;
                else if (edge.Kind == RoadKind.Street)
                {
                    streets++;
                    if (edge.Elevation == RoadElevationMode.Ground) groundStreets++;
                }
            }

            Assert.True(highways >= 3, $"Expected highway segments, got {highways}");
            int contacts = edges.FindAll(e => (e.EditFlags & (RoadEditFlags.HighwayRampShoulderStart |
                RoadEditFlags.HighwayRampShoulderEnd)) != 0).Count;
            Assert.True(contacts is 0 or 4);
            Assert.Equal(contacts == 4 ? 12 : 0, ramps);
            Assert.All(edges.FindAll(e => e.Kind == RoadKind.HighwayRamp), edge =>
            {
                Assert.NotEqual(0, edge.LaneFlags & RoadNetworkV2.HighwayTaperFlag);
                Assert.True(RoadProfile.Get(edge.Kind).Lanes[0].Forward);
            });
            Assert.All(edges.FindAll(e => e.Kind == RoadKind.Highway), edge =>
            {
                var connected = new List<EntityId>();
                foreach (var id in new[] { edge.StartNode, edge.EndNode })
                {
                    Assert.True(city.Roads.TryGetNode(id, out var node));
                    city.Roads.GetConnectedEdges(id, connected);
                    Assert.True(node.IsMapGate || connected.Count > 1, $"Highway ends at unconnected node {id}");
                }
            });
            Assert.True(streets >= 1, $"Expected connecting street, got {streets}");
            Assert.True(groundStreets >= 1, "Expected at least one ground Street segment for the player to build from.");

            // Verify bidirectional connectivity between map gate and a ground street via LaneGraph.
            city.Lanes.Build(city.Roads, city.Terrain);
            LaneId gateIn = default, gateOut = default;
            EntityId groundStreetEdge = default;
            LaneId streetForward = default, streetReverse = default;
            for (int i = 0; i < city.Lanes.EdgeLanes.Count; i++)
            {
                var lane = city.Lanes.EdgeLanes[i];
                if (lane.EdgeId == gateEdgeId)
                {
                    if (lane.FromNode == gate.Id && !gateIn.IsValid) gateIn = lane.Id;
                    if (lane.ToNode == gate.Id && !gateOut.IsValid) gateOut = lane.Id;
                }
                if (city.Roads.TryGetEdge(lane.EdgeId, out var e) &&
                    e.Kind == RoadKind.Street && e.Elevation == RoadElevationMode.Ground)
                {
                    if (!groundStreetEdge.IsValid) groundStreetEdge = lane.EdgeId;
                    if (lane.EdgeId == groundStreetEdge)
                    {
                        if (lane.Forward && !streetForward.IsValid) streetForward = lane.Id;
                        if (!lane.Forward && !streetReverse.IsValid) streetReverse = lane.Id;
                    }
                }
            }
            Assert.True(gateIn.IsValid && gateOut.IsValid && streetForward.IsValid && streetReverse.IsValid);
            var route = new List<LaneId>();
            Assert.True(
                city.Lanes.FindVehiclePath(gateIn, streetForward, RoadLaneAgents.Car, route) ||
                city.Lanes.FindVehiclePath(gateIn, streetReverse, RoadLaneAgents.Car, route),
                "No path from map gate to ground street.");
            Assert.True(
                city.Lanes.FindVehiclePath(streetForward, gateOut, RoadLaneAgents.Car, route) ||
                city.Lanes.FindVehiclePath(streetReverse, gateOut, RoadLaneAgents.Car, route),
                "No return path from ground street to map gate.");
        }

        [Theory]
        [InlineData(MapStyle.Continent, 7)]
        [InlineData(MapStyle.Continent, 19)]
        [InlineData(MapStyle.RiverDelta, 42)]
        [InlineData(MapStyle.Classic, 0)]
        [InlineData(MapStyle.Islands, 17)]
        [InlineData(MapStyle.CoastalBay, 611068)]
        [InlineData(MapStyle.HighlandValley, 294)]
        public void NewCityCreatesOneGateAndFreeAccessToTheStartingArea(MapStyle style, int seed)
        {
            var spec = new MapSpec(style, seed, coastalProfiles: style == MapStyle.CoastalBay);
            const int budget = 50000;
            var city = RestoredCityV2.Create(spec, budget);
            AssertValidStarterHighway(city, budget);

            city.Economy.Tick();
            Assert.Equal(0, city.Economy.Budget.Roads);
            Assert.Equal(budget, city.Economy.Money);
        }

        [Fact]
        public void StarterDiamondHasFourRampsAndTwoReachableGroundJunctions()
        {
            var terrain = new ContinuousHeightmap(257, 4f);
            for (int x = 0; x < terrain.VertexResolution; x++)
            for (int z = 0; z < terrain.VertexResolution; z++)
                terrain.SetHeight(x * terrain.VertexResolution + z,
                    8 + .55f * MathF.Sin(x * .085f) * MathF.Cos(z * .12f));
            var roads = new RoadNetworkV2(terrain.WorldSize);
            Assert.True(StarterHighwayV2.TryInstall(MapSpec.Classic, terrain, roads));
            var edges = GetAllEdges(roads);
            const RoadEditFlags shoulders = RoadEditFlags.HighwayRampShoulderStart | RoadEditFlags.HighwayRampShoulderEnd;
            var contacts = edges.FindAll(e => (e.EditFlags & shoulders) != 0);
            Assert.Equal(4, contacts.Count);
            Assert.Equal(2, contacts.FindAll(e => (e.EditFlags & RoadEditFlags.HighwayRampShoulderStart) != 0).Count);
            Assert.Equal(2, contacts.FindAll(e => (e.EditFlags & RoadEditFlags.HighwayRampShoulderEnd) != 0).Count);
            Assert.Contains(edges, e => e.Kind == RoadKind.Avenue);

            var terminals = new List<EntityId>();
            var connected = new List<EntityId>();
            foreach (var opening in contacts)
            {
                bool exit = (opening.EditFlags & RoadEditFlags.HighwayRampShoulderStart) != 0;
                var seam = exit ? opening.EndNode : opening.StartNode;
                roads.GetConnectedEdges(seam, connected);
                Assert.Equal(2, connected.Count);
                Assert.True(roads.TryGetEdge(Assert.Single(connected, id => id != opening.Id), out var auxiliary));
                Assert.Equal(RoadKind.HighwayRamp, auxiliary.Kind);
                Assert.InRange(auxiliary.Length, 60, 91);
            }

            var nodeIds = new List<EntityId>();
            roads.CopyNodeIds(nodeIds);
            foreach (var id in nodeIds)
            {
                roads.GetConnectedEdges(id, connected);
                if (connected.Count != 4) continue;
                var arms = edges.FindAll(e => connected.Contains(e.Id));
                if (arms.Exists(e => e.Kind != RoadKind.HighwayRamp && e.Kind != RoadKind.Street)) continue;
                Assert.Equal(2, arms.FindAll(e => e.Kind == RoadKind.HighwayRamp).Count);
                Assert.Equal(2, arms.FindAll(e => e.Kind == RoadKind.Street).Count);
                Assert.All(arms, arm => Assert.Equal(RoadElevationMode.Ground, arm.Elevation));
                terminals.Add(id);
            }
            Assert.Equal(2, terminals.Count);

            int crossings = 0;
            var intersections = new List<CurveIntersection>();
            for (int i = 0; i < edges.Count; i++)
            for (int j = i + 1; j < edges.Count; j++)
            {
                var a = edges[i];
                var b = edges[j];
                RoadIntersectionMath.FindIntersectionsXZ(a.Curve, b.Curve, intersections);
                foreach (var hit in intersections)
                {
                    var first = Endpoint(a, hit.TA);
                    if (first.IsValid && first == Endpoint(b, hit.TB)) continue;
                    var low = hit.PointA.Y < hit.PointB.Y ? a : b;
                    var high = low.Id == a.Id ? b : a;
                    Assert.Equal(RoadKind.Highway, low.Kind);
                    Assert.Equal(RoadElevationMode.Ground, low.Elevation);
                    Assert.Equal(RoadKind.Street, high.Kind);
                    Assert.Equal(RoadElevationMode.Elevated, high.Elevation);
                    Assert.True(hit.VerticalGap - RoadBuilderV2.BridgeDeckThickness >= 4.5f);
                    crossings++;
                }
            }
            Assert.Equal(1, crossings);

            static EntityId Endpoint(RoadEdge e, float t) => t <= .001f ? e.StartNode :
                t >= .999f ? e.EndNode : default;

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var gate = Assert.Single(GetMapGates(roads));
            var entry = new List<LaneId>();
            var departure = new List<LaneId>();
            foreach (var lane in lanes.EdgeLanes)
            {
                if (lane.FromNode == gate.Id) entry.Add(lane.Id);
                if (lane.ToNode == gate.Id) departure.Add(lane.Id);
            }
            var route = new List<LaneId>();
            foreach (var terminal in terminals)
            {
                Assert.Contains(lanes.EdgeLanes, lane => lane.FromNode == terminal &&
                    roads.TryGetEdge(lane.EdgeId, out var edge) && edge.Kind == RoadKind.Street &&
                    entry.Exists(gateIn => lanes.FindVehiclePath(gateIn, lane.Id, RoadLaneAgents.Car, route)));
                Assert.Contains(lanes.EdgeLanes, lane => lane.ToNode == terminal &&
                    roads.TryGetEdge(lane.EdgeId, out var edge) && edge.Kind == RoadKind.Street &&
                    departure.Exists(gateOut => lanes.FindVehiclePath(lane.Id, gateOut, RoadLaneAgents.Car, route)));
            }
            int directionalConnections = 0;
            foreach (var c in lanes.Connectors)
            {
                var entryLane = lanes.EdgeLanes[c.Incoming.Index];
                var exitLane = lanes.EdgeLanes[c.Outgoing.Index];
                Assert.True(roads.TryGetEdge(entryLane.EdgeId, out var from));
                Assert.True(roads.TryGetEdge(exitLane.EdgeId, out var to));
                bool exit = from.Kind == RoadKind.Highway && to.Kind == RoadKind.HighwayRamp;
                if (!exit && (from.Kind != RoadKind.HighwayRamp || to.Kind != RoadKind.Highway)) continue;
                directionalConnections++;
                var travelLane = exit ? entryLane : exitLane;
                Assert.False(travelLane.RightAdjacentLane.IsValid);
                var direction = exit ? entryLane.EndTangent : exitLane.StartTangent;
                var rampPoint = exit ? to.Curve.P0 : from.Curve.P3;
                Assert.True(roads.TryGetNode(c.NodeId, out var node));
                Assert.True(Vec3.Dot(rampPoint - node.Position, new Vec3(direction.Z, 0, -direction.X)) > 0);
            }
            Assert.Equal(4, directionalConnections);

            foreach (var edge in edges)
            {
                int steps = (int)Math.Ceiling(edge.Length / 2);
                float half = RoadProfile.Get(edge).RoadwayHalfWidth;
                for (int i = 0; i <= steps; i++)
                {
                    edge.Curve.SampleAtDistance(edge.Length * i / steps, out var p, out var tangent);
                    var right = new Vec2(tangent.Z, -tangent.X).Normalized;
                    for (int side = -2; side <= 2; side++)
                    {
                        var at = new Vec2(p.X, p.Z) + right * (side * half / 2);
                        Assert.True(terrain.SampleHeight(at.X, at.Z) <= p.Y + .14f,
                            $"Terrain buries {edge.Kind} at ({at.X:F1}, {at.Z:F1})");
                    }
                }
            }
        }

        [Fact]
        public void StarterUsesAStreetWhenTheDiamondDoesNotFit()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            Assert.True(StarterHighwayV2.TryInstall(MapSpec.Classic, terrain, roads));
            var edges = GetAllEdges(roads);
            Assert.DoesNotContain(edges, e => e.Kind == RoadKind.HighwayRamp);
            var street = Assert.Single(edges, e => e.Kind == RoadKind.Street);
            Assert.Equal(RoadElevationMode.Ground, street.Elevation);
            Assert.Contains(edges, e => e.Kind == RoadKind.Highway && e.EndNode == street.StartNode);
        }

        [Fact]
        public void SameSeedProducesIdenticalStarterRoute()
        {
            var spec = new MapSpec(MapStyle.Continent, 12345);
            var first = RestoredCityV2.Create(spec);
            var second = RestoredCityV2.Create(spec);

            string jsonA = Encode(CitySnapshotV2.Capture(first));
            string jsonB = Encode(CitySnapshotV2.Capture(second));
            Assert.Equal(jsonA, jsonB);
        }

        [Fact]
        public void MapGateEdgeIsProtectedFromDemolition()
        {
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.Continent, 9));
            var gate = Assert.Single(GetMapGates(city.Roads));
            var connected = new List<EntityId>();
            city.Roads.GetConnectedEdges(gate.Id, connected);
            var gateEdge = Assert.Single(connected);

            Assert.True(RoadBuilderV2.IsMapGateEdge(city.Roads, gateEdge));

            bool foundNonGate = false;
            foreach (var edge in GetAllEdges(city.Roads))
            {
                if (edge.Id == gateEdge) continue;
                Assert.False(RoadBuilderV2.IsMapGateEdge(city.Roads, edge.Id));
                foundNonGate = true;
            }
            Assert.True(foundNonGate);

            // Even if an edge is removed at the network layer, the map gate node itself is never pruned.
            Assert.True(city.Roads.RemoveEdge(gateEdge));
            Assert.True(city.Roads.TryGetNode(gate.Id, out var remaining) && remaining.IsMapGate);
        }

        [Fact]
        public void SaveAndReloadPreservesGateAndHighwayWithoutDuplicating()
        {
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.RiverDelta, 42));
            int nodesBefore = city.Roads.NodeCount;
            int edgesBefore = city.Roads.EdgeCount;
            var gateBefore = Assert.Single(GetMapGates(city.Roads));

            var snapshot = CitySnapshotV2.Capture(city);
            string json = Encode(snapshot);
            var decoded = Decode(json);
            UnityJsonSaveTests.LikeJsonUtility(decoded);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(decoded, out var restored));
            Assert.Equal(nodesBefore, restored.Roads.NodeCount);
            Assert.Equal(edgesBefore, restored.Roads.EdgeCount);
            var gateAfter = Assert.Single(GetMapGates(restored.Roads));
            Assert.Equal(gateBefore.Position, gateAfter.Position);
            Assert.Equal(json, Encode(CitySnapshotV2.Capture(restored)));
        }

        [Fact]
        public void LegacySaveWithoutGateGetsStarterHighwayWhenClearAndNotAgainOnNextLoad()
        {
            var spec = new MapSpec(MapStyle.Continent, 9);
            var legacy = MakeLegacySnapshotWithoutRoads(spec, budget: 35000);
            UnityJsonSaveTests.LikeJsonUtility(legacy);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(legacy, out var restored));
            AssertValidStarterHighway(restored, expectedBudget: 35000);

            int nodesOnce = restored.Roads.NodeCount;
            int edgesOnce = restored.Roads.EdgeCount;
            var savedAgain = Decode(Encode(CitySnapshotV2.Capture(restored)));
            UnityJsonSaveTests.LikeJsonUtility(savedAgain);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(savedAgain, out var reloaded));
            Assert.Equal(nodesOnce, reloaded.Roads.NodeCount);
            Assert.Equal(edgesOnce, reloaded.Roads.EdgeCount);
            Assert.Single(GetMapGates(reloaded.Roads));
        }

        [Fact]
        public void LegacyDiamondStillLoadsWithItsOriginalJunctionsAndLaneConnections()
        {
            var map = new MapSpec(MapStyle.Continent, 9);
            var terrain = ContinuousHeightmap.FromMapSpec(map);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var start = new Vec3(400, 12, 400);
            var end = new Vec3(800, 12, 400);
            var highway = roads.AddEdge(roads.AddNode(start), roads.AddNode(end),
                CubicBezier3D.Line(start, end), RoadKind.Highway);
            Assert.True(RoadBuilderV2.TryPlaceDiamondInterchange(roads, null, highway, .5f, 80, RoadKind.Street,
                out _, out var failure), failure.ToString());
            var oldEdges = GetAllEdges(roads);
            var originalLanes = new LaneGraph();
            originalLanes.Build(roads, terrain);
            var originalTurns = GetHighwayRampTurns(originalLanes);
            Assert.NotEmpty(originalTurns);
            var buildings = new BuildingManagerV2(roads, terrain, 50000);
            var legacy = CitySnapshotV2.Capture(new CityEconomyV2(buildings), map);
            var saved = Decode(Encode(legacy));
            UnityJsonSaveTests.LikeJsonUtility(saved);

            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            foreach (var edge in oldEdges)
            {
                Assert.True(restored.Roads.TryGetEdge(edge.Id, out var loaded));
                Assert.Equal(Encode(new SavedRoadEdge(edge)), Encode(new SavedRoadEdge(loaded)));
                if (edge.Kind != RoadKind.HighwayRamp) continue;
                foreach (var node in new[] { edge.StartNode, edge.EndNode })
                {
                    var old = JunctionSolver.SolveForRendering(roads, node, terrain);
                    var current = JunctionSolver.SolveForRendering(restored.Roads, node, terrain);
                    Assert.Equal(JunctionKind.Intersection, current.Kind);
                    Assert.Equal(old.RoadwayPolygon.Length, current.RoadwayPolygon.Length);
                }
            }
            restored.Lanes.Build(restored.Roads, restored.Terrain);
            var turns = GetHighwayRampTurns(restored.Lanes);
            Assert.Subset(turns, originalTurns);

            HashSet<(EntityId, EntityId)> GetHighwayRampTurns(LaneGraph graph)
            {
                var turns = new HashSet<(EntityId, EntityId)>();
                foreach (var c in graph.Connectors)
                {
                    var from = graph.EdgeLanes[c.Incoming.Index].EdgeId;
                    var to = graph.EdgeLanes[c.Outgoing.Index].EdgeId;
                    if (!roads.TryGetEdge(from, out var a) || !roads.TryGetEdge(to, out var b)) continue;
                    if ((a.Kind == RoadKind.Highway && b.Kind == RoadKind.HighwayRamp) ||
                        (a.Kind == RoadKind.HighwayRamp && b.Kind == RoadKind.Highway)) turns.Add((from, to));
                }
                return turns;
            }
        }

        [Fact]
        public void LegacySaveWithoutGateSkipsStarterHighwayWhenBlockedByBuildingRoadOrZone()
        {
            var spec = new MapSpec(MapStyle.Continent, 9);
            var reference = RestoredCityV2.Create(spec);
            Vec3 blockPoint = default;
            foreach (var edge in GetAllEdges(reference.Roads))
            {
                if (edge.Kind == RoadKind.Street && edge.Elevation == RoadElevationMode.Ground)
                {
                    blockPoint = edge.Curve.Evaluate(0.5f);
                    break;
                }
            }
            Assert.NotEqual(default, blockPoint);

            // 1. Blocked by an existing building.
            var buildingBlocked = MakeLegacySnapshotWithoutRoads(spec, budget: 40000);
            buildingBlocked.Buildings = new[]
            {
                new SavedBuildingEntity(new BuildingEntity
                {
                    Id = new EntityId(0, 1),
                    Model = BuildingModel.SmallPark,
                    Position = blockPoint,
                    Width = 12,
                    Depth = 12,
                    Height = 4,
                    Footprint = Obb2D.FromAngle(new Vec2(blockPoint.X, blockPoint.Z), 6, 6, 0)
                })
            };
            UnityJsonSaveTests.LikeJsonUtility(buildingBlocked);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(buildingBlocked, out var withBuilding));
            Assert.Empty(GetMapGates(withBuilding.Roads));
            Assert.Equal(0, withBuilding.Roads.EdgeCount);
            Assert.True(withBuilding.Buildings.TryGet(new EntityId(0, 1), out _));

            // 2. Blocked by an existing road.
            var roadBlocked = MakeLegacySnapshotWithoutRoads(spec, budget: 40000);
            var a = new RoadNode { Id = new EntityId(0, 1), Position = new Vec3(blockPoint.X - 30, blockPoint.Y, blockPoint.Z) };
            var b = new RoadNode { Id = new EntityId(1, 1), Position = new Vec3(blockPoint.X + 30, blockPoint.Y, blockPoint.Z) };
            var existingRoad = new RoadEdge
            {
                Id = new EntityId(0, 1),
                StartNode = a.Id,
                EndNode = b.Id,
                Curve = CubicBezier3D.Line(a.Position, b.Position),
                Kind = RoadKind.Street,
                Elevation = RoadElevationMode.Ground
            };
            roadBlocked.RoadNodes = new[] { new SavedRoadNode(a), new SavedRoadNode(b) };
            roadBlocked.RoadEdges = new[] { new SavedRoadEdge(existingRoad) };
            UnityJsonSaveTests.LikeJsonUtility(roadBlocked);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(roadBlocked, out var withRoad));
            Assert.Empty(GetMapGates(withRoad.Roads));
            Assert.Equal(1, withRoad.Roads.EdgeCount);

            // 3. Blocked by an existing painted zone strip alongside a nearby road.
            var terrain = ContinuousHeightmap.FromMapSpec(spec);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var ra = new Vec3(blockPoint.X - 40, terrain.SampleHeight(blockPoint.X - 40, blockPoint.Z + 18), blockPoint.Z + 18);
            var rb = new Vec3(blockPoint.X + 40, terrain.SampleHeight(blockPoint.X + 40, blockPoint.Z + 18), blockPoint.Z + 18);
            var nearEdge = roads.AddEdge(roads.AddNode(ra), roads.AddNode(rb), CubicBezier3D.Line(ra, rb), RoadKind.Street);
            var zones = new ZoneStripSystem(roads, terrain);
            zones.SyncWithRoadNetwork();
            int painted = zones.FillEdgeSide(nearEdge, -1, ZoneCategory.Residential, ZoneDensity.Low);
            painted += zones.FillEdgeSide(nearEdge, 1, ZoneCategory.Residential, ZoneDensity.Low);
            Assert.True(painted > 0);
            var buildings = new BuildingManagerV2(roads, terrain, 40000, zones);
            var zoneBlocked = CitySnapshotV2.Capture(new CityEconomyV2(buildings), spec);
            UnityJsonSaveTests.LikeJsonUtility(zoneBlocked);
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(zoneBlocked, out var withZone));
            Assert.Empty(GetMapGates(withZone.Roads));
            Assert.Equal(1, withZone.Roads.EdgeCount);
        }

        [Fact]
        public void SandboxCityStillGetsStarterHighwayAndFreeBuilding()
        {
            var city = RestoredCityV2.Create(new MapSpec(MapStyle.Continent, 11), 0, sandbox: true);
            AssertValidStarterHighway(city, expectedBudget: 0);
            Assert.True(city.Economy.Sandbox);
            Assert.Equal(int.MaxValue, city.Economy.UnlockPopulation);
            Assert.True(city.Buildings.TryPlaceManual(BuildingModel.WindPlant, city.Terrain.StartPosition, 0, 1, out _));
        }

        private static CitySnapshotV2 MakeLegacySnapshotWithoutRoads(MapSpec spec, int budget)
        {
            var terrain = ContinuousHeightmap.FromMapSpec(spec);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, budget, districts: districts);
            return CitySnapshotV2.Capture(new CityEconomyV2(buildings), spec);
        }
    }
}
