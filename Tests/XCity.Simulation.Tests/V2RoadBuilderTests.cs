using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    [CollectionDefinition("V2 allocation measurements", DisableParallelization = true)]
    public sealed class V2AllocationMeasurements { }

    [Collection("V2 allocation measurements")]
    public class V2RoadBuilderTests
    {
        private static Vec3 P(float x, float z, float y = 0) => new Vec3(x, y, z);
        private static CubicBezier3D Line(float x, float z, float u, float v, float y = 0) => CubicBezier3D.Line(P(x, z, y), P(u, v, y));
        private static EntityId Existing(RoadNetworkV2 n, CubicBezier3D c, RoadKind kind = RoadKind.Street, RoadElevationMode mode = RoadElevationMode.Ground) =>
            n.AddEdge(n.AddNode(c.P0), n.AddNode(c.P3), c, kind, mode);
        private static RoadBuildPlan Quote(RoadNetworkV2 n, CubicBezier3D c, ContinuousHeightmap map = null, float lift = 0)
        {
            var request = new RoadBuildRequest { Curve = c, ElevationOffset = lift };
            RoadBuilderV2.QuoteRoad(n, map, request, out var p);
            return p;
        }

        [Fact]
        public void DetachedPreviewEdgeUsesTheElevationOfItsPiece()
        {
            // Live detached streets are restricted to ground; exercise non-default elevation at the conversion boundary.
            var plan = new RoadBuildPlan { Request = new RoadBuildRequest { DetachedAccess = true } };
            plan.Pieces.Add(Line(32, 48, 56, 48, 8));
            plan.PieceElevations.Add(RoadElevationMode.Elevated);

            Assert.True(plan.TryGetDetachedEdge(out var edge));
            Assert.Equal(RoadElevationMode.Elevated, edge.Elevation);
        }

        [Theory]
        [InlineData(RoadKind.Street, 2, false, 16)]
        [InlineData(RoadKind.Street, 4, false, 22)]
        [InlineData(RoadKind.Street, 6, false, 28)]
        [InlineData(RoadKind.OneWay, 2, false, 16)]
        [InlineData(RoadKind.Boulevard, 2, true, 24)]
        [InlineData(RoadKind.Avenue, 4, true, 30)]
        [InlineData(RoadKind.Street, 6, true, 36)]
        public void UrbanRoadChargesTheQuotedPricePerMeter(RoadKind kind, int lanes, bool trees, int price)
        {
            byte flags = RoadProfile.EncodeLaneFlags(0, lanes, trees);
            Assert.Equal(price, RoadProfile.Get(kind, flags).CostPerMeter);
            Assert.Equal(price, RoadProfile.Get(kind, flags, RoadEditFlags.NoCurbParking).CostPerMeter);

            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, CityBuildRules.StartingMoney);
            var economy = new CityEconomyV2(buildings);
            var request = new RoadBuildRequest
            {
                Curve = Line(32, 48, 96, 48),
                Kind = kind,
                LaneFlags = flags,
                Budget = economy.Money
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.Equal(64 * price, plan.EstimatedCost);
            Assert.True(economy.TryBuildRoad(plan));
            Assert.Equal(CityBuildRules.StartingMoney - 64 * price, economy.Money);
        }

        [Fact]
        public void TwoLaneStreetBranchesFromSixLaneStreetAfterUpgrade()
        {
            var terrain = new ContinuousHeightmap(65, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            var economy = new CityEconomyV2(new BuildingManagerV2(roads, terrain, CityBuildRules.StartingMoney));
            var avenue = roads.AddEdge(roads.AddNode(P(32, 100)), roads.AddNode(P(192, 100)),
                Line(32, 100, 192, 100), RoadKind.Street, laneFlags: RoadProfile.EncodeLaneFlags(0, 4, false));
            byte sixLanes = RoadProfile.EncodeLaneFlags(0, 6, false);
            Assert.True(RoadBuilderV2.TryEditEdge(roads, terrain, avenue, RoadKind.Street, sixLanes,
                RoadEditFlags.None, out _, out var failure), failure.ToString());

            var request = new RoadBuildRequest
            {
                Curve = Line(112, 100, 112, 117.1f),
                Kind = RoadKind.Street,
                LaneFlags = RoadProfile.EncodeLaneFlags(0, 2, false),
                StartSplitEdge = avenue,
                Budget = economy.Money
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, request, out var plan), plan.Failure.ToString());
            Assert.True(economy.TryBuildRoad(plan));

            var connected = new List<EntityId>();
            roads.QueryNodesInRadius(new Vec2(112, 100), .1f, connected);
            roads.GetConnectedEdges(Assert.Single(connected), connected);
            Assert.Equal(3, connected.Count);
            int twoLaneBranches = 0;
            foreach (var id in connected)
            {
                Assert.True(roads.TryGetEdge(id, out var edge));
                int lanes = RoadProfile.Get(edge).Lanes.Length;
                if (lanes == 2) twoLaneBranches++;
                else Assert.Equal(6, lanes);
            }
            Assert.Equal(1, twoLaneBranches);
        }

        [Fact]
        public void DeletingRoadAndOrphanSignalClearsOverridesAndUndoRestoresThem()
        {
            var roads = new RoadNetworkV2();
            var a = P(40, 100);
            var b = P(180, 100);
            var start = roads.AddNode(a, hasTrafficLight: true);
            var edge = roads.AddEdge(start, roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            Assert.True(roads.SetLaneTurnMask(edge, 0, LaneTurnMask.Left));
            Assert.True(roads.SetJunctionSignalConfig(start, SignalPhaseMode.SplitLeftTurn, 12, 9));
            Assert.True(roads.RemoveEdge(edge));
            Assert.Equal(LaneTurnMask.All, roads.GetLaneTurnMask(edge, 0));
            Assert.False(roads.TryGetStoredJunctionSignalConfig(start, out _));
            Assert.True(roads.Undo());
            Assert.Equal(LaneTurnMask.Left, roads.GetLaneTurnMask(edge, 0));
            Assert.True(roads.TryGetStoredJunctionSignalConfig(start, out var config));
            Assert.Equal(12, config.GreenA);
            Assert.True(roads.Redo());
            Assert.Equal(LaneTurnMask.All, roads.GetLaneTurnMask(edge, 0));
            Assert.False(roads.TryGetStoredJunctionSignalConfig(start, out _));
        }

        [Fact]
        public void ZeroBlendQuayStillGradesThePromenade()
        {
            var map = new ContinuousHeightmap(17, 4);
            var edits = new System.Collections.Generic.List<HeightEdit>();
            TerrainCutAndFill.ApplyQuayBackfill(map, new Vec2(16, 20), new Vec2(40, 20),
                3f, 8f, 1, 0, edits);
            Assert.NotEmpty(edits);
            Assert.Equal(3f, map.SampleHeight(24, 24));
            Assert.Equal(0f, map.SampleHeight(12, 24));
        }

        [Fact]
        public void RoadRaySelectsTunnelSeparatelyFromRoadAboveIt()
        {
            var roads = new RoadNetworkV2();
            var a = new Vec3(40, 0, 100);
            var b = new Vec3(180, 0, 100);
            var surface = roads.AddEdge(roads.AddNode(a), roads.AddNode(b), CubicBezier3D.Line(a, b), RoadKind.Street);
            var down = new Vec3(0, -6, 0);
            var tunnel = roads.AddEdge(roads.AddNode(a + down), roads.AddNode(b + down),
                CubicBezier3D.Line(a + down, b + down), RoadKind.Street, RoadElevationMode.Tunnel);
            var snap = new RoadSnapEngine();
            var origin = new Vec3(100, 50, 100);
            Assert.True(snap.TryPickRoad(roads, origin, new Vec3(0, -1, 0), 80, out var hit));
            Assert.Equal(surface, hit.TargetEdge);
            Assert.True(snap.TryPickRoad(roads, origin, new Vec3(0, -1, 0), 80, out hit, tunnelsOnly: true));
            Assert.Equal(tunnel, hit.TargetEdge);
        }

        [Fact]
        public void RayPicksRoundedDeckEndPastTheRoadStrip()
        {
            var network = new RoadNetworkV2();
            var id = Existing(network, Line(100, 100, 160, 100, 6), mode: RoadElevationMode.Elevated);
            Assert.True(network.TryGetEdge(id, out var deck));
            var snap = new RoadSnapEngine();
            Assert.True(snap.TryPickRoad(network, P(162, 100, 25), new Vec3(0, -1, 0), 25, out var end));
            Assert.Equal(RoadSnapKind.Node, end.Kind);
            Assert.Equal(deck.EndNode, end.TargetNode);
            Assert.Equal(6, end.Position.Y);
            Assert.True(end.IsDeck);
            Assert.False(snap.TryPickRoad(network, P(160 + RoadProfile.Get(deck).HalfWidth + 1, 100, 25), new Vec3(0, -1, 0), 25, out _));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnchoredStreetClimbsContinuesLevelAndLandsWithUndo(bool splitStart)
        {
            var network = new RoadNetworkV2();
            var terrain = new ContinuousHeightmap(129, 4);
            var first = Existing(network, Line(80, 100, splitStart ? 240 : 160, 100));
            var last = Existing(network, Line(80, 310, 240, 310));
            Assert.True(network.TryGetEdge(first, out var entry));
            var point = P(160, 100);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(point, P(160, 115)),
                StartNode = splitStart ? default : entry.EndNode,
                StartSplitEdge = splitStart ? first : default,
                ElevationOffset = 6
            };
            int before = network.Version;
            Assert.False(RoadBuilderV2.QuoteRoad(network, terrain, request, out var shortPlan));
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, shortPlan.Failure);
            Assert.Equal(before, network.Version);
            Assert.Equal(2, network.EdgeCount);
            Assert.False(RoadBuilderV2.CommitRoad(network, terrain, shortPlan, out _));

            request.Curve = CubicBezier3D.Line(point, P(160, 160));
            Assert.True(RoadBuilderV2.QuoteRoad(network, terrain, request, out var climb), climb.Failure.ToString());
            var up = Assert.Single(climb.NewEdges);
            Assert.Equal(RoadElevationMode.Elevated, Assert.Single(climb.NewEdgeElevations));
            Assert.Equal(0, up.P0.Y);
            Assert.Equal(6, up.P3.Y);
            Assert.Equal(0, up.Tangent(0).Y);
            Assert.Equal(0, up.Tangent(1).Y);
            Assert.Equal(splitStart, climb.SplitEdges.Count > 0);
            Assert.True(RoadBuilderV2.CommitRoad(network, terrain, climb, out var undoClimb));
            var nearby = new List<EntityId>();
            network.QueryNodesInRadius(new Vec2(160, 100), .001f, nearby);
            Assert.True(splitStart || Assert.Single(nearby) == entry.EndNode);
            network.GetConnectedEdges(Assert.Single(nearby), nearby);
            Assert.Equal(splitStart ? 3 : 2, nearby.Count);

            network.QueryNodesInRadius(new Vec2(160, 160), .001f, nearby);
            request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(up.P3, P(160, 210)),
                StartNode = Assert.Single(nearby),
                ElevationOffset = 6
            };
            Assert.True(RoadBuilderV2.QuoteRoad(network, terrain, request, out var deck), deck.Failure.ToString());
            var flat = Assert.Single(deck.NewEdges);
            Assert.Equal(6, flat.P0.Y);
            Assert.Equal(6, flat.P3.Y);
            Assert.Equal(RoadElevationMode.Elevated, Assert.Single(deck.NewEdgeElevations));
            Assert.True(RoadBuilderV2.CommitRoad(network, terrain, deck, out var undoDeck));

            network.QueryNodesInRadius(new Vec2(160, 210), .001f, nearby);
            request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(flat.P3, P(160, 310)),
                StartNode = Assert.Single(nearby),
                EndSplitEdge = last
            };
            Assert.True(RoadBuilderV2.QuoteRoad(network, terrain, request, out var descent), descent.Failure.ToString());
            Assert.Contains(descent.SplitEdges, cut => cut.Edge == last);
            Assert.Equal(6, descent.NewEdges[0].P0.Y);
            Assert.Equal(0, descent.NewEdges[descent.NewEdges.Count - 1].P3.Y);
            Assert.True(RoadBuilderV2.CommitRoad(network, terrain, descent, out var undoDescent));
            Assert.True(undoDescent.Undo());
            Assert.True(undoDeck.Undo());
            Assert.True(undoClimb.Undo());
            Assert.Equal(2, network.EdgeCount);
            Assert.True(network.TryGetEdge(first, out _));
            Assert.True(network.TryGetEdge(last, out _));
            var deltas = new List<HeightEdit>();
            terrain.ExtractHeightDeltas(deltas);
            Assert.Empty(deltas);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CrossingUsesOneSharedNodeAndPreservesCenterlines(bool curved)
        {
            var n = new RoadNetworkV2();
            var a = curved ? new CubicBezier3D(P(20, 70), P(50, 45), P(90, 95), P(120, 70)) : Line(20, 70, 120, 70);
            var b = curved ? new CubicBezier3D(P(70, 20), P(95, 50), P(45, 90), P(70, 120)) : Line(70, 20, 70, 120);
            var id = Existing(n, a);
            var plan = Quote(n, b);
            Assert.True(plan.IsValid, plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out var record));
            var hits = new List<EntityId>(); n.QueryNodesInRadius(new Vec2(70, 70), .001f, hits);
            n.GetConnectedEdges(Assert.Single(hits), hits);
            Assert.Equal(4, hits.Count);
            foreach (var child in hits)
            {
                Assert.True(n.TryGetEdge(child, out var e));
                for (int i = 0; i <= 10; i++)
                {
                    var p = e.Curve.Evaluate(i / 10f);
                    a.ClosestPoint(new Vec2(p.X, p.Z), out _, out float da);
                    b.ClosestPoint(new Vec2(p.X, p.Z), out _, out float db);
                    Assert.True(Math.Min(da, db) < 1e-6f);
                }
            }
            Assert.True(record.Undo());
            Assert.Equal(1, n.EdgeCount);
            Assert.True(n.TryGetEdge(id, out _));
            Assert.True(record.Redo());
            foreach (var child in hits) Assert.True(n.TryGetEdge(child, out _));
        }

        [Fact]
        public void CubicCrossesOneLineThreeTimesAtMapScale()
        {
            // z = 1800 + 100(t-.2)(t-.5)(t-.8); x = 1600 + 150t.
            var wave = new CubicBezier3D(P(1600, 1792), P(1650, 1814), P(1700, 1786), P(1750, 1808));
            var line = Line(1600, 1800, 1750, 1800, 3.4f);
            var hits = new List<CurveIntersection>();
            RoadIntersectionMath.FindIntersectionsXZ(wave, line, hits);
            Assert.Equal(3, hits.Count);
            for (int i = 0; i < hits.Count; i++)
            {
                float t = .2f + .3f * i;
                Assert.InRange(Math.Abs(hits[i].TA - t), 0, 1e-5f);
                Assert.InRange(Vec3.Distance(hits[i].PointA, P(1600 + 150 * t, 1800)), 0, .000099f);
                Assert.Equal(3.4f, hits[i].VerticalGap, 5);
            }
        }

        [Fact]
        public void TwoParallelStreetsReturnWithTheirOriginalIds()
        {
            var n = new RoadNetworkV2();
            var a = Existing(n, Line(50, 20, 50, 140));
            var b = Existing(n, Line(90, 20, 90, 140));
            var p = Quote(n, Line(20, 60, 120, 60));
            Assert.Equal(2, p.SplitEdges.Count);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out var record));
            Assert.Equal(7, n.EdgeCount);
            Assert.True(record.Undo());
            Assert.True(n.TryGetEdge(a, out _) && n.TryGetEdge(b, out _));
            Assert.Equal(2, n.EdgeCount);
        }

        [Fact]
        public void TwoCrossingsSplitTheSameOldCurveInParameterOrder()
        {
            var n = new RoadNetworkV2();
            var arch = new CubicBezier3D(P(30, 30), P(30, 140), P(150, 140), P(150, 30));
            Existing(n, arch);
            var p = Quote(n, Line(10, 80, 180, 80));
            Assert.True(p.IsValid, p.Failure.ToString());
            Assert.Equal(2, p.SplitEdges.Count);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out _));
            Assert.Equal(6, n.EdgeCount);
        }

        [Fact]
        public void VerticalClearanceAndGeometryFailures()
        {
            var n = new RoadNetworkV2(); Existing(n, Line(20, 70, 160, 70));
            var p = Quote(n, Line(70, 20, 70, 140), lift: 3.4f);
            Assert.Empty(p.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(n, null, p, out _));
            Assert.Equal(2, n.EdgeCount);
            Assert.Equal(RoadBuildFailure.AngleTooSharp, Quote(n, Line(30, 68, 150, 72)).Failure);
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, Quote(n, CubicBezier3D.Line(P(20, 30), P(120, 30, 80))).Failure);
            Assert.Equal(RoadBuildFailure.TurnTooSharp, Quote(n, new CubicBezier3D(P(40, 40), P(42, 40), P(42, 41), P(40, 41))).Failure);
        }

        [Fact]
        public void OverlappingDeckWidthsNeedClearanceWithoutACenterlineCrossing()
        {
            var n = new RoadNetworkV2();
            Existing(n, Line(20, 70, 160, 70));
            Assert.Equal(RoadBuildFailure.InsufficientClearance, Quote(n, Line(24, 76, 155, 76), lift: 2).Failure);
            Assert.True(Quote(n, Line(24, 76, 155, 76), lift: 3.4f).IsValid);
        }

        [Fact]
        public void BridgeArchesOverEightyMetreRiverAndVehiclesFollowTheDeck()
        {
            var map = new ContinuousHeightmap(97, 4);
            for (int x = 0; x < map.VertexResolution; x++)
            for (int z = 0; z < map.VertexResolution; z++)
                map.SetHeight(x * map.VertexResolution + z, x >= 30 && x < 50 ? -5 : 2.2f);
            var network = new RoadNetworkV2(map.WorldSize);
            var road = Line(48, 160, 268, 160, 2.2f);
            var bridge = Quote(network, road, map);
            Assert.True(bridge.IsValid, bridge.Failure.ToString());
            Assert.Equal(RoadElevationMode.Bridge, bridge.Elevation);
            var arc = Assert.Single(bridge.NewEdges);
            Assert.Equal(road.P0, arc.P0);
            Assert.Equal(road.P3, arc.P3);
            Assert.True(arc.Evaluate(.5f).Y >= 5.5f);
            Assert.True(arc.MaxGrade() <= RoadProfile.Get(RoadKind.Street).MaxGrade);
            for (int i = 0; i <= 240; i++)
            {
                var p = arc.Evaluate(i / 240f);
                if (map.WaterDepth(p.X, p.Z) >= HarborDockV2.NavigationDepth)
                    Assert.True(p.Y - RoadBuilderV2.BridgeDeckThickness >= RoadBuilderV2.NavigationClearance);
            }
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, Quote(network, Line(112, 160, 208, 160, 2.2f), map).Failure);
            Assert.True(RoadBuilderV2.CommitRoad(network, map, bridge, out _));
            var graph = new LaneGraph();
            graph.Build(network, map);
            var fleet = new VehicleSimulationV2(network, graph, new TrafficSignalSystemV2(network, graph));
            var lane = graph.EdgeLanes[0];
            var car = fleet.Spawn(VehicleRole.Car, new[] { lane.Id }, 0);
            Assert.True(car.IsValid);
            Assert.True(fleet.SampleVehiclePose(car, out var previous, out _, out _));
            float heightStart = previous.Y, heightMax = heightStart;
            bool descended = false;
            for (int i = 0; i < 700 && fleet.TryGetVehicle(car, out var agent) && agent.Active; i++)
            {
                fleet.Step(.05f);
                Assert.True(fleet.SampleVehiclePose(car, out var current, out _, out _));
                descended |= heightMax - current.Y > .025f;
                if (descended) Assert.True(current.Y <= previous.Y + .025f);
                Assert.InRange(Math.Abs(previous.Y - current.Y), 0, .25f);
                previous = current;
                heightMax = Math.Max(heightMax, current.Y);
            }
            Assert.True(descended);
            Assert.True(heightMax > heightStart + 3f);
            Assert.InRange(previous.Y, heightStart - .1f, heightStart + .1f);
        }

        [Theory]
        [InlineData(37, RoadBridgeStyle.ConcreteGirder)]
        [InlineData(50, RoadBridgeStyle.SteelArch)]
        public void AutomaticRiverBridgeUsesOneJoinedBuildWithDryApproachesAndNavigableDeck(
            int farBank, RoadBridgeStyle expected)
        {
            var map = RiverMap(farBank);
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = P(35, 120, 2.2f);
            var end = P(315, 168, 3.2f);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                Kind = RoadKind.Street,
                BridgeStyle = RoadBridgeStyle.Automatic
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var quote), quote.Failure.ToString());
            Assert.Equal(expected, quote.BridgeStyle);
            Assert.InRange(quote.BridgeClearance, RoadBuilderV2.NavigationClearance, 7f);
            Assert.Equal(3, quote.NewEdges.Count);
            Assert.NotEqual(RoadElevationMode.Bridge, quote.NewEdgeElevations[0]);
            Assert.Equal(RoadElevationMode.Bridge, quote.NewEdgeElevations[1]);
            Assert.NotEqual(RoadElevationMode.Bridge, quote.NewEdgeElevations[2]);
            Assert.Equal(start, quote.NewEdges[0].P0);
            Assert.Equal(end, quote.NewEdges[2].P3);
            Assert.Equal(quote.NewEdges[0].P3, quote.NewEdges[1].P0);
            Assert.Equal(quote.NewEdges[1].P3, quote.NewEdges[2].P0);
            Assert.Equal(quote.NewEdges[1].Length, quote.BridgeLength, 3);
            Assert.True(quote.BridgeLength < quote.MeasuredLength);
            Assert.All(quote.NewEdges, curve => Assert.True(curve.MaxGrade() <= RoadProfile.Get(RoadKind.Street).MaxGrade));
            request.Budget = quote.EstimatedCost - 1;
            Assert.False(RoadBuilderV2.QuoteRoad(roads, map, request, out var insufficient));
            Assert.Equal(RoadBuildFailure.InsufficientFunds, insufficient.Failure);
            Assert.Equal(0, roads.EdgeCount);

            Assert.True(RoadBuilderV2.CommitRoad(roads, map, quote, out var undo));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.Equal(3, ids.Count);
            Assert.True(roads.TryGetEdge(ids[1], out var deck));
            Assert.Equal(expected, deck.Bridge.Style);
            Assert.Equal(quote.NewEdges[1].Evaluate(.5f), deck.Curve.Evaluate(.5f));
            var graph = new LaneGraph();
            graph.Build(roads, map);
            var route = new List<LaneId>();
            LaneId entryLane = default, exitLane = default;
            foreach (var lane in graph.EdgeLanes)
            {
                if (!lane.Forward) continue;
                if (lane.EdgeId == ids[0]) entryLane = lane.Id;
                if (lane.EdgeId == ids[2]) exitLane = lane.Id;
            }
            Assert.True(entryLane.IsValid && exitLane.IsValid);
            Assert.True(graph.FindVehiclePath(entryLane, exitLane, RoadLaneAgents.Car, route));
            Assert.Contains(graph.EdgeLanes, lane => lane.EdgeId == deck.Id && route.Contains(lane.Id));
            Assert.True(undo.Undo());
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(undo.Redo());
            Assert.True(roads.TryGetEdge(ids[1], out deck));
            Assert.Equal(expected, deck.Bridge.Style);

            var buildings = new BuildingManagerV2(roads, map, 200000);
            var saved = CitySnapshotV2.Capture(new CityEconomyV2(buildings), new MapSpec(MapStyle.RiverDelta, 1));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.True(restored.Roads.TryGetEdge(deck.Id, out var restoredDeck));
            Assert.Equal(expected, restoredDeck.Bridge.Style);
            Assert.Equal(deck.Bridge.SpanLength, restoredDeck.Bridge.SpanLength);
            Assert.Equal(RoadBridgeStyle.Legacy, new SavedRoadEdge { Elevation = RoadElevationMode.Bridge }.Value.Bridge.Style);
        }

        [Fact]
        public void TightConcreteBridgeRaisesItsDeckAndGradesFreeBanksInOneBuild()
        {
            var map = RiverMap(37);
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = P(96, 140, map.SampleHeight(96, 140));
            var end = P(170, 140, map.SampleHeight(170, 140));
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                BridgeStyle = RoadBridgeStyle.ConcreteGirder
            };

            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
            Assert.Equal(RoadBridgeStyle.ConcreteGirder, plan.BridgeStyle);
            Assert.True(plan.BridgeGradeAdjusted);
            Assert.True(plan.BridgeStartAdjustment > 0 || plan.BridgeEndAdjustment > 0);
            Assert.True(plan.BridgeDeckTarget >= RoadBuilderV2.NavigationClearance + RoadBuilderV2.ConcreteDeckThickness);
            Assert.True(plan.BridgeClearance >= RoadBuilderV2.NavigationClearance);
            Assert.True(plan.GradingCost > 0);
            Assert.All(plan.NewEdges, edge => Assert.True(edge.MaxGrade() <= RoadProfile.Get(RoadKind.Street).MaxGrade));

            Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out var undo));
            Assert.True(map.SampleHeight(start.X, start.Z) > start.Y || map.SampleHeight(end.X, end.Z) > end.Y);
            Assert.True(undo.Undo());
            Assert.Equal(start.Y, map.SampleHeight(start.X, start.Z));
            Assert.Equal(end.Y, map.SampleHeight(end.X, end.Z));
        }

        [Fact]
        public void UnevenRiverLandingFitsTheFreeBankAndKeepsAnExistingRoadLevel()
        {
            var map = RiverMap(37);
            for (int x = 0; x < map.VertexResolution; x++)
                for (int z = 0; z < map.VertexResolution; z++)
                    if (x < 30 || x >= 37)
                        map.SetHeight(x * map.VertexResolution + z, x < 30 ? 6f : 17.1f);

            var roads = new RoadNetworkV2(map.WorldSize);
            var start = P(100, 140, 6f);
            var end = P(170, 140, 17.1f);
            EntityId startNode = default, endNode = default;
            roads.Execute(n =>
            {
                startNode = n.AddNode(start);
                endNode = n.AddNode(end);
            });
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, end),
                BridgeStyle = RoadBridgeStyle.Automatic,
                StartNode = startNode
            };

            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var fitted), fitted.Failure.ToString());
            Assert.Equal(0, fitted.BridgeStartAdjustment);
            Assert.True(fitted.BridgeEndAdjustment < 0);
            Assert.Equal(start, fitted.NewEdges[0].P0);
            Assert.Equal(end.Y + fitted.BridgeEndAdjustment, fitted.NewEdges[fitted.NewEdges.Count - 1].P3.Y, 3);

            request.EndNode = endNode;
            Assert.False(RoadBuilderV2.QuoteRoad(roads, map, request, out var locked));
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, locked.Failure);
            Assert.True(locked.MinimumGradeLength > 70f);
            Assert.True(float.IsFinite(locked.BridgeDeckTarget));
        }

        [Fact]
        public void ManualArchCostsMoreAndKeepsItsShapeAcrossRoadEdits()
        {
            var map = RiverMap(39);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = Line(30, 150, 320, 150, 2.2f),
                BridgeStyle = RoadBridgeStyle.ConcreteGirder
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var concrete), concrete.Failure.ToString());
            request.BridgeStyle = RoadBridgeStyle.SteelArch;
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var arch), arch.Failure.ToString());
            Assert.True(arch.EstimatedCost > concrete.EstimatedCost);
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, arch, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(ids[1], out var deck));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, deck.Id, 8f, deck.Length - 8f, out var middle, out var undo));
            Assert.True(roads.TryGetEdge(middle, out var edited));
            Assert.Equal(RoadBridgeStyle.SteelArch, edited.Bridge.Style);
            Assert.InRange(edited.Bridge.From, .01f, .40f);
            Assert.InRange(edited.Bridge.To, .60f, .99f);
            Assert.Equal(deck.Bridge.SpanLength, edited.Bridge.SpanLength);
            Assert.Equal(deck.Bridge.ArchHeight(.5f), edited.Bridge.ArchHeight(edited.Bridge.Position(.5f)), 2);
            Assert.True(undo.Undo());

            var larger = RiverMap(50);
            request.BridgeStyle = RoadBridgeStyle.ConcreteGirder;
            Assert.False(RoadBuilderV2.QuoteRoad(new RoadNetworkV2(larger.WorldSize), larger, request, out var doesNotFit));
            Assert.Equal(RoadBuildFailure.BridgeStyleDoesNotFit, doesNotFit.Failure);
        }

        [Theory]
        [InlineData(50, RoadBridgeStyle.SteelTruss)]
        [InlineData(78, RoadBridgeStyle.TwinTowerCableStayed)]
        public void NewBridgeStylesBuildAcrossDiagonalRiversAndRoundTrip(int farBank, RoadBridgeStyle style)
        {
            var map = RiverMap(farBank);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(34, 122, 2.2f), P(360, 151, 3.2f)),
                Kind = RoadKind.Street,
                BridgeStyle = style
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var quote), quote.Failure.ToString());
            Assert.Equal(style, quote.BridgeStyle);
            Assert.Equal(3, quote.NewEdges.Count);
            Assert.True(quote.BridgeClearance >= RoadBuilderV2.NavigationClearance);
            if (style == RoadBridgeStyle.TwinTowerCableStayed)
            {
                var span = quote.NewEdges[1];
                Assert.True(map.WaterDepth(span.P0.X, span.P0.Z) < HarborDockV2.NavigationDepth);
                Assert.True(map.WaterDepth(span.P3.X, span.P3.Z) < HarborDockV2.NavigationDepth);
                var channel = span.Evaluate(.5f);
                Assert.True(map.WaterDepth(channel.X, channel.Z) >= HarborDockV2.NavigationDepth);
                request.BridgeStyle = RoadBridgeStyle.Automatic;
                Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var automatic), automatic.Failure.ToString());
                Assert.Equal(style, automatic.BridgeStyle);
            }

            Assert.True(RoadBuilderV2.CommitRoad(roads, map, quote, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(ids[1], out var original));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, original.Id, 8, original.Length - 8, out var middle, out _));
            var saved = CitySnapshotV2.Capture(new CityEconomyV2(new BuildingManagerV2(roads, map, 200000)),
                new MapSpec(MapStyle.RiverDelta, 7));
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restored));
            Assert.True(restored.Roads.TryGetEdge(middle, out var deck));
            Assert.Equal(style, deck.Bridge.Style);
            Assert.True(RoadBuilderV2.TryBridgeNeighbor(restored.Roads, deck, false, out var start));
            Assert.True(RoadBuilderV2.TryBridgeNeighbor(restored.Roads, deck, true, out var end));
            Assert.Equal(0f, start.Bridge.From);
            Assert.Equal(1f, end.Bridge.To);
            Assert.Equal(original.Bridge.SpanLength, deck.Bridge.SpanLength);
        }

        [Fact]
        public void BridgeChangeUpdatesWholeSpanAndChargesOnceWithoutRebuildingRoads()
        {
            var map = RiverMap(50);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(35, 125, 2.2f), P(320, 145, 3.2f)),
                BridgeStyle = RoadBridgeStyle.SteelArch
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var quote), quote.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, quote, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(ids[1], out var original));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, original.Id, 10, original.Length - 9, out var middle, out _));
            Assert.True(roads.TryGetEdge(middle, out var beforeChange));
            var city = new CityEconomyV2(new BuildingManagerV2(roads, map, 200000));
            int beforeFunds = city.AvailableFunds;
            Assert.Equal(RoadBuildFailure.BridgeStyleDoesNotFit,
                city.QuoteBridgeChange(middle, RoadBridgeStyle.TwinTowerCableStayed, null, out _));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked,
                city.QuoteBridgeChange(middle, RoadBridgeStyle.SteelTruss, (p, _) => p.Y > 8, out _));
            Assert.Equal(RoadBuildFailure.None,
                city.QuoteBridgeChange(middle, RoadBridgeStyle.SteelTruss, null, out int price));
            Assert.True(price > 0);
            Assert.True(city.TryChangeBridge(middle, RoadBridgeStyle.SteelTruss, null, out var undo, out var redo, out var failure),
                failure.ToString());
            Assert.Equal(beforeFunds - price, city.AvailableFunds);
            AssertBridge(RoadBridgeStyle.SteelTruss);
            Assert.True(undo());
            Assert.Equal(beforeFunds, city.AvailableFunds);
            AssertBridge(RoadBridgeStyle.SteelArch);
            Assert.True(redo());
            Assert.Equal(beforeFunds - price, city.AvailableFunds);
            AssertBridge(RoadBridgeStyle.SteelTruss);
            Assert.True(RoadBuilderV2.TryBridgeNeighbor(roads, GetMiddle(), false, out var bankPiece));
            roads.Execute(n => n.RemoveEdge(bankPiece.Id));
            Assert.Equal(RoadBuildFailure.BridgeSpanIncomplete,
                city.QuoteBridgeChange(middle, RoadBridgeStyle.SteelArch, null, out _));

            RoadEdge GetMiddle()
            {
                Assert.True(roads.TryGetEdge(middle, out var deck));
                return deck;
            }

            void AssertBridge(RoadBridgeStyle style)
            {
                Assert.True(roads.TryGetEdge(middle, out var deck));
                Assert.Equal(beforeChange.StartNode, deck.StartNode);
                Assert.Equal(beforeChange.EndNode, deck.EndNode);
                Assert.Equal(beforeChange.Curve.P1, deck.Curve.P1);
                Assert.Equal(beforeChange.LaneFlags, deck.LaneFlags);
                Assert.Equal(beforeChange.EditFlags, deck.EditFlags);
                Assert.Equal(style, deck.Bridge.Style);
                Assert.True(RoadBuilderV2.TryBridgeNeighbor(roads, deck, false, out var start));
                Assert.True(RoadBuilderV2.TryBridgeNeighbor(roads, deck, true, out var end));
                Assert.Equal(style, start.Bridge.Style);
                Assert.Equal(style, end.Bridge.Style);
                Assert.Equal(5, roads.EdgeCount);
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void BridgePickedFromAnObliqueCameraCanBeChanged(bool legacy)
        {
            var map = RiverMap(50);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(34, 140, 2.2f), P(338, 140, 3.2f)),
                BridgeStyle = RoadBridgeStyle.Automatic
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out _));
            var span = plan.NewEdges[1];
            var center = span.Evaluate(.5f);
            var origin = center + new Vec3(0, 30, -62);
            var direction = (center - origin).Normalized;
            var snap = new RoadSnapEngine();
            Assert.True(snap.TryPickRoad(roads, origin, direction, 120, out var hit));
            Assert.Equal(RoadElevationMode.Bridge, hit.Elevation);
            Assert.True(roads.TryGetEdge(hit.TargetEdge, out var original));
            if (legacy)
            {
                original.Bridge = default;
                roads.Execute(n => n.UpdateEdge(original));
            }

            var city = new CityEconomyV2(new BuildingManagerV2(roads, map, 200000));
            Assert.True(city.TryChangeBridge(hit.TargetEdge, RoadBridgeStyle.SteelTruss, null, out var undo, out _, out var issue),
                issue.ToString());
            Assert.True(roads.TryGetEdge(hit.TargetEdge, out var updated));
            Assert.Equal(RoadBridgeStyle.SteelTruss, updated.Bridge.Style);
            Assert.Equal(original.Curve.P0, updated.Curve.P0);
            Assert.Equal(original.Curve.P3, updated.Curve.P3);
            Assert.True(undo());
            Assert.True(roads.TryGetEdge(hit.TargetEdge, out updated));
            Assert.Equal(original.Bridge.Style, updated.Bridge.Style);
        }

        [Fact]
        public void AutoAlignmentKeepsCableStayedStyleAndExistingBankConnections()
        {
            var map = RiverMap(78);
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = P(34, 132, 2.2f);
            var end = P(353, 132, 3.2f);
            EntityId a = default, b = default;
            roads.Execute(n => { a = n.AddNode(start); b = n.AddNode(end); });
            var request = new RoadBuildRequest
            {
                Curve = new CubicBezier3D(start, P(140, 245, 2.53f), P(246, 245, 2.86f), end),
                BridgeStyle = RoadBridgeStyle.TwinTowerCableStayed,
                StartNode = a,
                EndNode = b
            };
            Assert.Equal(BridgeStyleFit.TightCurve, RoadBuilderV2.InspectBridgeAlignment(map, request));
            Assert.False(RoadBuilderV2.QuoteRoad(roads, map, request, out var original));
            Assert.Equal(RoadBuildFailure.BridgeStyleDoesNotFit, original.Failure);
            Assert.True(RoadBuilderV2.TryAlignRiverBridge(roads, map, request, 0, out var aligned, out var failure),
                failure.ToString());
            Assert.Equal(RoadBridgeStyle.TwinTowerCableStayed, aligned.BridgeStyle);
            Assert.Equal(start, aligned.NewEdges[0].P0);
            Assert.Equal(end, aligned.NewEdges[aligned.NewEdges.Count - 1].P3);
            Assert.True(aligned.Request.Curve.P1.Z < request.Curve.P1.Z);
            Assert.True(aligned.BridgeClearance >= RoadBuilderV2.NavigationClearance);
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, aligned, out var undo));
            Assert.True(undo.Undo());
            Assert.Equal(0, roads.EdgeCount);
            Assert.True(roads.TryGetNode(a, out var first) && first.Position.Equals(start));
            Assert.True(roads.TryGetNode(b, out var last) && last.Position.Equals(end));
        }

        [Fact]
        public void AutoAlignmentCanFindTheFarBankWithoutMovingTheConnectedEnd()
        {
            var map = RiverMap(78);
            var roads = new RoadNetworkV2(map.WorldSize);
            var start = P(40, 147, 2.2f);
            var wetEnd = P(303, 147, -5);
            EntityId node = default;
            roads.Execute(n => node = n.AddNode(start));
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(start, wetEnd),
                StartNode = node,
                BridgeStyle = RoadBridgeStyle.TwinTowerCableStayed
            };
            Assert.Equal(BridgeStyleFit.NoCrossing, RoadBuilderV2.InspectBridgeAlignment(map, request));
            Assert.True(RoadBuilderV2.TryAlignRiverBridge(roads, map, request, 0, out var fitted, out var issue), issue.ToString());
            Assert.Equal(RoadBridgeStyle.TwinTowerCableStayed, fitted.BridgeStyle);
            Assert.Equal(start, fitted.Request.Curve.P0);
            Assert.True(map.IsLand(fitted.Request.Curve.P3.X, fitted.Request.Curve.P3.Z));
            Assert.False(RoadBuilderV2.TryAlignRiverBridge(roads, map, request, 200f, out _, out _));
            Assert.Equal(0, roads.EdgeCount);
        }

        [Fact]
        public void BridgeChangePreviewUsesTheNewStyleAcrossTheSpanWithoutMutatingTheCity()
        {
            var map = RiverMap(50);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(35, 126, 2.2f), P(325, 148, 3.2f)),
                BridgeStyle = RoadBridgeStyle.SteelArch
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var build), build.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, build, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(ids[1], out var deck));
            Assert.True(RoadBuilderV2.TrySplitEdgeSpan(roads, deck.Id, 8, deck.Length - 8, out var middle, out _));
            var economy = new CityEconomyV2(new BuildingManagerV2(roads, map, 200000));
            int balance = economy.AvailableFunds, version = roads.Version;

            Assert.Equal(RoadBuildFailure.None, economy.PreviewBridgeChange(middle, RoadBridgeStyle.SteelTruss,
                null, out int price, out var preview, out var pieces));
            Assert.True(price > 0);
            Assert.Equal(3, preview.EdgeCount);
            foreach (var piece in pieces)
            {
                Assert.True(roads.TryGetEdge(piece.Id, out var live));
                Assert.True(preview.TryGetEdge(piece.Id, out var proposed));
                Assert.Equal(RoadBridgeStyle.SteelArch, live.Bridge.Style);
                Assert.Equal(RoadBridgeStyle.SteelTruss, proposed.Bridge.Style);
                Assert.Equal(live.Curve.P0, proposed.Curve.P0);
                Assert.Equal(live.Curve.P3, proposed.Curve.P3);
                Assert.Equal(live.StartNode, proposed.StartNode);
                Assert.Equal(live.EndNode, proposed.EndNode);
            }
            Assert.Equal(RoadBuildFailure.BridgeStyleDoesNotFit,
                economy.PreviewBridgeChange(middle, RoadBridgeStyle.TwinTowerCableStayed, null, out _, out var rejected, out _));
            Assert.Null(rejected);
            Assert.Equal(balance, economy.AvailableFunds);
            Assert.Equal(version, roads.Version);
        }

        [Fact]
        public void CableStayedConversionChecksBuildableTowerFootprintsAndSameDeck()
        {
            var map = RiverMap(66);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(34, 126, 2.2f), P(355, 141, 3.2f)),
                BridgeStyle = RoadBridgeStyle.SteelArch
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var quote), quote.Failure.ToString());
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, quote, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(ids[1], out var old));
            var city = new CityEconomyV2(new BuildingManagerV2(roads, map, 200000));

            Assert.Equal(RoadBuildFailure.ObstacleBlocked, city.QuoteBridgeChange(old.Id,
                RoadBridgeStyle.TwinTowerCableStayed, (p, _) => p.X < old.Curve.P0.X && p.Y > old.Curve.P0.Y + 12, out _));
            Assert.True(city.TryChangeBridge(old.Id, RoadBridgeStyle.TwinTowerCableStayed, null, out _, out _, out var issue),
                issue.ToString());
            Assert.True(roads.TryGetEdge(old.Id, out var updated));
            Assert.Equal(old.Curve.P0, updated.Curve.P0);
            Assert.Equal(old.Curve.P3, updated.Curve.P3);
            Assert.Equal(old.Curve.P2, updated.Curve.P2);
            Assert.Equal(RoadBridgeStyle.TwinTowerCableStayed, updated.Bridge.Style);
        }

        [Fact]
        public void AutomaticBridgeWaitsForTheOtherBankAndDoesNotChangeDryRoads()
        {
            var map = RiverMap(50);
            var roads = new RoadNetworkV2(map.WorldSize);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(P(40, 160, 2.2f), P(150, 160, -5)),
                BridgeStyle = RoadBridgeStyle.Automatic
            };
            Assert.False(RoadBuilderV2.QuoteRoad(roads, map, request, out var incomplete));
            Assert.Equal(RoadBuildFailure.BridgeNeedsLanding, incomplete.Failure);
            Assert.Equal(0, roads.EdgeCount);

            request.Curve = Line(40, 120, 90, 120, 2.2f);
            request.BridgeStyle = RoadBridgeStyle.SteelArch;
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var dry), dry.Failure.ToString());
            Assert.Equal(RoadElevationMode.Ground, Assert.Single(dry.NewEdgeElevations));
            Assert.Equal(0, dry.BridgeLength);
        }

        private static ContinuousHeightmap RiverMap(int farBank)
        {
            var map = new ContinuousHeightmap(97, 4);
            for (int x = 0; x < map.VertexResolution; x++)
            for (int z = 0; z < map.VertexResolution; z++)
                map.SetHeight(x * map.VertexResolution + z, x >= 30 && x < farBank ? -5 : x < farBank ? 2.2f : 3.2f);
            return map;
        }

        [Fact]
        public void GradingAndNetworkShareOneUndoHistory()
        {
            var n = new RoadNetworkV2(); var map = new ContinuousHeightmap(41, 4);
            var curve = Line(20, 64, 120, 64);
            Assert.Equal(RoadElevationMode.Elevated, Quote(n, curve, map, 2).Elevation);
            Assert.Equal(RoadElevationMode.Tunnel, Quote(n, curve, map, -3).Elevation);
            map.SetHeight(16 * 41 + 16, -2);
            Assert.Equal(RoadElevationMode.Bridge, Quote(n, curve, map).Elevation);
            map.SetHeight(16 * 41 + 16, 0);
            var p = Quote(n, curve, map, 1);
            Assert.True(p.GradingCost > 0);
            Assert.Equal(0, map.SampleHeight(64, 64));
            Assert.True(RoadBuilderV2.CommitRoad(n, map, p, out var record));
            var after = new List<HeightEdit>(); map.ExtractHeightDeltas(after);
            Assert.NotEmpty(after);
            Assert.True(n.Undo());
            var current = new List<HeightEdit>(); map.ExtractHeightDeltas(current);
            Assert.Empty(current);
            Assert.True(record.Redo()); map.ExtractHeightDeltas(current); Assert.Equal(after, current);
            n.AddNode(P(5, 5));
            Assert.False(record.Undo());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DiamondHasFourDirectedRampsAndGradeSeparatedCrossing(bool elevated)
        {
            var n = new RoadNetworkV2();
            var highway = Existing(n, Line(20, 160, 320, 160, elevated ? 5 : 0), RoadKind.Highway,
                elevated ? RoadElevationMode.Elevated : RoadElevationMode.Ground);
            int edgesBefore = n.EdgeCount;
            Assert.True(RoadBuilderV2.QuoteDiamondInterchange(n, null, highway, .5f, out var preview, out var reason), reason.ToString());
            Assert.Equal(7, preview.Length);
            Assert.Equal(edgesBefore, n.EdgeCount);
            var economy = new CityEconomyV2(new BuildingManagerV2(n, new ContinuousHeightmap(), 100000));
            int cash = economy.Money;
            Assert.True(economy.TryPlaceDiamond(highway, .5f, RoadKind.Street, out var undo, out var redo, out reason), reason.ToString());
            Assert.Equal(cash - RoadBuilderV2.DiamondInterchangeCost, economy.Money);
            var edges = new List<EntityId>(); n.QueryEdgesInBounds(new Bounds2D(0, 0, 400, 400), edges);
            int ramps = 0, streets = 0;
            foreach (var id in edges)
            {
                n.TryGetEdge(id, out var e);
                if (e.Kind == RoadKind.HighwayRamp) { ramps++; Assert.InRange(e.Curve.MaxGrade(), 0, .101f); }
                if (e.Kind == RoadKind.Street) { streets++; Assert.Equal(elevated ? RoadElevationMode.Ground : RoadElevationMode.Elevated, e.Elevation); }
            }
            Assert.Equal(4, ramps); Assert.Equal(3, streets);
            Assert.True(undo());
            Assert.True(n.TryGetEdge(highway, out _));
            Assert.Equal(cash, economy.Money);
            Assert.Equal(edgesBefore, n.EdgeCount);
            Assert.True(redo());
            Assert.Equal(cash - RoadBuilderV2.DiamondInterchangeCost, economy.Money);
            Assert.Equal(edges.Count, n.EdgeCount);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(true, false)]
        public void OneWayHighwayConnectionBuildsATaperWithDirectionalLaneAccess(bool elevated, bool exit)
        {
            var roads = new RoadNetworkV2();
            var map = new ContinuousHeightmap(129, 4);
            float deck = elevated ? 6 : 0;
            var highway = Existing(roads, Line(40, 240, 460, 240, deck), RoadKind.Highway,
                elevated ? RoadElevationMode.Elevated : RoadElevationMode.Ground);
            var anchor = P(240, 240, deck);
            var foot = P(exit ? 430 : 50, 180);
            var request = new RoadBuildRequest
            {
                Curve = exit ? CubicBezier3D.Line(anchor, foot) : CubicBezier3D.Line(foot, anchor),
                Kind = RoadKind.OneWay,
                StartSplitEdge = exit ? highway : default,
                EndSplitEdge = exit ? default : highway
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var quote), quote.Failure.ToString());
            Assert.Equal(3, quote.NewEdges.Count);
            var opening = quote.NewEdges[exit ? 0 : 2];
            var auxiliary = quote.NewEdges[1];
            var branchCurve = quote.NewEdges[exit ? 2 : 0];
            var shoulderAnchor = exit ? opening.P0 : opening.P3;
            Assert.Equal(0, (exit ? branchCurve.P3 : branchCurve.P0).Y, 3);
            Assert.Equal(deck, shoulderAnchor.Y, 3);
            Assert.True(shoulderAnchor.Z < anchor.Z - 7);
            Assert.InRange(auxiliary.Length, 60, 91);
            float auxiliaryOffset = RoadProfile.Get(RoadKind.Highway).RoadwayHalfWidth +
                RoadProfile.Get(RoadKind.HighwayRamp).RoadwayHalfWidth;
            for (int i = 0; i <= 10; i++)
                Assert.InRange(240 - auxiliary.Evaluate(i / 10f).Z, auxiliaryOffset - .02f, auxiliaryOffset + 1.2f);
            float turnDegrees = MathF.Atan2(MathF.Abs(branchCurve.Tangent(exit ? 0 : 1).Z),
                MathF.Abs(branchCurve.Tangent(exit ? 0 : 1).X)) * 180 / MathF.PI;
            Assert.InRange(turnDegrees, 3, 6);
            foreach (var curve in quote.NewEdges)
            {
                var profile = RoadProfile.Get(RoadKind.HighwayRamp);
                Assert.InRange(curve.MaxGrade(), 0, profile.MaxGrade);
                Assert.True(curve.MinHorizontalRadius() >= profile.MinTurnRadius);
            }
            Assert.True(RoadBuilderV2.CommitRoad(roads, map, quote, out _));

            var ids = new List<EntityId>();
            roads.QueryNodesInRadius(new Vec2(240, 240), .01f, ids);
            var node = Assert.Single(ids);
            var geometry = JunctionSolver.SolveForRendering(roads, node, map);
            Assert.Equal(JunctionKind.HighwayTaper, geometry.Kind);
            Assert.Empty(geometry.RoadwayPolygon);
            Assert.Empty(geometry.OuterPolygon);
            Assert.Empty(geometry.StopLines);
            Assert.All(geometry.Arms, arm => Assert.Equal(0, arm.TrimDistance));

            Assert.True(roads.TryGetEdge(Assert.Single(geometry.Arms, a => a.Kind == RoadKind.Highway &&
                a.IsStartOfEdge == exit).EdgeId, out var taperMain));
            float half = RoadProfile.Get(RoadKind.HighwayRamp).RoadwayHalfWidth;
            float shoulder = RoadProfile.Get(RoadKind.Highway).RoadwayHalfWidth;
            bool sawPartialWidth = false;
            for (int i = 0; i <= 64; i++)
            {
                float t = (exit ? i : 64 - i) / 64f;
                var center = opening.Evaluate(t);
                var right = Vec3.Cross(new Vec3(0, 1, 0), opening.Tangent(t)).Normalized;
                JunctionSolver.ClipHighwayTaper(taperMain, center, right, half, out float lo, out float hi,
                    out float rise, out bool joined);
                if (i == 0) Assert.InRange(hi - lo, 0, .15f);
                if (i == 64) Assert.Equal(2 * half, hi - lo);
                if (hi - lo < .001f || !joined) continue;
                sawPartialWidth = true;
                Assert.Equal(deck, center.Y + rise, 3);
                Assert.True((center + right * lo).Z <= 240 - shoulder + .001f);
                Assert.True((center + right * hi).Z <= 240 - shoulder + .001f);
            }
            Assert.True(sawPartialWidth);

            EntityId branch = Assert.Single(geometry.Arms, a => a.Kind == RoadKind.HighwayRamp).EdgeId;
            var lanes = new LaneGraph();
            lanes.Build(roads, map);
            var connector = Assert.Single(lanes.Connectors, c => c.NodeId == node &&
                (lanes.EdgeLanes[c.Incoming.Index].EdgeId == branch || lanes.EdgeLanes[c.Outgoing.Index].EdgeId == branch));
            var highwayLane = lanes.EdgeLanes[(exit ? connector.Incoming : connector.Outgoing).Index];
            Assert.True(highwayLane.Forward);
            Assert.False(highwayLane.RightAdjacentLane.IsValid);
            Assert.Equal(branch, lanes.EdgeLanes[(exit ? connector.Outgoing : connector.Incoming).Index].EdgeId);
        }

        [Fact]
        public void OneWayCannotBranchAgainstTheCarriageway()
        {
            var roads = new RoadNetworkV2();
            var highway = Existing(roads, Line(40, 240, 460, 240), RoadKind.Highway);
            var request = new RoadBuildRequest
            {
                Curve = Line(240, 240, 120, 180), Kind = RoadKind.OneWay, StartSplitEdge = highway
            };
            Assert.False(RoadBuilderV2.QuoteRoad(roads, null, request, out var quote));
            Assert.Equal(RoadBuildFailure.RampWrongDirection, quote.Failure);
            Assert.False(RoadBuilderV2.CommitRoad(roads, null, quote, out _));
            Assert.Equal(1, roads.EdgeCount);
        }

        [Fact]
        public void OneWayCanLeaveAtAContinuousHighwayNodeWithoutSplittingEitherArm()
        {
            var roads = new RoadNetworkV2();
            var anchor = P(240, 240);
            var join = roads.AddNode(anchor);
            roads.AddEdge(roads.AddNode(P(40, 240)), join, Line(40, 240, 240, 240), RoadKind.Highway);
            roads.AddEdge(join, roads.AddNode(P(460, 240)), Line(240, 240, 460, 240), RoadKind.Highway);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(anchor, P(360, 180)), Kind = RoadKind.OneWay, StartNode = join
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var quote), quote.Failure.ToString());
            Assert.Empty(quote.SplitEdges);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, quote, out _));
            Assert.Equal(3, roads.EdgeCount);
            Assert.Equal(JunctionKind.HighwayTaper, JunctionSolver.Solve(roads, join).Kind);
        }

        [Fact]
        public void OneWayAwayFromHighwayKeepsItsNormalProfile()
        {
            var roads = new RoadNetworkV2();
            var request = new RoadBuildRequest { Curve = Line(80, 100, 240, 100), Kind = RoadKind.OneWay };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var quote));
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, quote, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            Assert.True(roads.TryGetEdge(Assert.Single(ids), out var edge));
            Assert.Equal(RoadKind.OneWay, edge.Kind);
            Assert.Equal((byte)0, edge.LaneFlags);
        }

        [Theory]
        [InlineData(RoadKind.Street, RoadElevationMode.Elevated)]
        [InlineData(RoadKind.HighwayRamp, RoadElevationMode.Bridge)]
        public void DeckStartSplitsThePickedRoadAndLandsOnGround(RoadKind kind, RoadElevationMode mode)
        {
            var n = new RoadNetworkV2();
            var map = new ContinuousHeightmap(129, 4);
            var ground = Existing(n, Line(80, 100, 240, 100));
            var deck = Existing(n, Line(80, 100, 240, 100, 10), RoadKind.Highway, mode);
            var snap = new RoadSnapEngine();
            // An oblique click reaches the deck at Z=100 and the terrain at Z=110.
            var direction = new Vec3(0, -1, 1).Normalized;
            Assert.True(snap.TryPickRoad(n, P(160, 10, 100), direction, MathF.Sqrt(2) * 100, out var start));
            Assert.Equal(deck, start.TargetEdge);
            Assert.Equal(10, start.Position.Y, 3);
            Assert.Equal(ground, snap.Snap(n, new Vec2(160, 100), groundOnly: true).TargetEdge);
            var request = new RoadBuildRequest
            {
                Kind = kind, Curve = CubicBezier3D.Line(start.Position, P(160, 300)), StartSplitEdge = deck
            };
            Assert.True(RoadBuilderV2.QuoteRoad(n, map, request, out var plan), plan.Failure.ToString());
            Assert.Equal(2, plan.NewEdges.Count);
            Assert.Equal(new[] { RoadElevationMode.Elevated, RoadElevationMode.Ground }, plan.NewEdgeElevations);
            Assert.All(plan.NewEdges, c => Assert.True(c.MaxGrade() <= RoadProfile.Get(kind).MaxGrade));
            Assert.Equal(0, plan.NewEdges[0].P3.Y, 3);
            Assert.Equal(0, plan.NewEdges[0].Tangent(1).Y, 3);
            Assert.Equal(0, plan.NewEdges[1].P3.Y, 3);
            Assert.True(RoadBuilderV2.CommitRoad(n, map, plan, out var undo));
            Assert.False(n.TryGetEdge(deck, out _));
            Assert.True(n.TryGetEdge(ground, out _));
            var connected = new List<EntityId>();
            n.QueryNodesInRadius(new Vec2(160, 100), .001f, connected);
            var deckNode = Assert.Single(connected);
            Assert.True(n.TryGetNode(deckNode, out var join));
            Assert.Equal(10, join.Position.Y, 3);
            n.GetConnectedEdges(deckNode, connected);
            Assert.Equal(3, connected.Count);
            Assert.True(undo.Undo());
            Assert.True(n.TryGetEdge(deck, out _));

            request.ElevationOffset = 6;
            Assert.True(RoadBuilderV2.QuoteRoad(n, map, request, out plan), plan.Failure.ToString());
            var lifted = Assert.Single(plan.NewEdges);
            Assert.Equal(10, lifted.P0.Y, 3);
            Assert.Equal(6, lifted.P3.Y, 3);

            request.ElevationOffset = 0;
            var avenue = Existing(n, Line(80, 300, 240, 300), RoadKind.Avenue);
            request.EndSplitEdge = avenue;
            Assert.True(RoadBuilderV2.QuoteRoad(n, map, request, out plan), plan.Failure.ToString());
            Assert.Contains(plan.SplitEdges, cut => cut.Edge == avenue);

            request.EndSplitEdge = default;
            request.Curve = CubicBezier3D.Line(start.Position, P(160, 125));
            Assert.False(RoadBuilderV2.QuoteRoad(n, map, request, out plan));
            Assert.Equal(RoadBuildFailure.SlopeTooSteep, plan.Failure);
            Assert.True(plan.MinimumGradeLength >= 10 / RoadProfile.Get(kind).MaxGrade - .01f);
            Assert.Contains(" m", UiText.RoadFailure(plan.Failure, plan.MinimumGradeLength));
        }

        [Fact]
        public void SnapToBodyBuildsATeeAndStalePlanCannotEditTheNetwork()
        {
            var n = new RoadNetworkV2();
            var edge = Existing(n, Line(20, 70, 160, 70));
            var snap = new RoadSnapEngine().Snap(n, new Vec2(80, 73));
            Assert.Equal(edge, snap.TargetEdge);
            var request = new RoadBuildRequest { Curve = CubicBezier3D.Line(P(80, 10), snap.Position), EndSplitEdge = snap.TargetEdge };
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out var plan));
            Assert.True(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            Assert.False(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            var ids = new List<EntityId>();
            n.QueryNodesInRadius(new Vec2(80, 70), .01f, ids);
            n.GetConnectedEdges(Assert.Single(ids), ids);
            Assert.Equal(3, ids.Count);
        }

        [Fact]
        public void BudgetFootprintAndObstacleChangesAreRechecked()
        {
            var n = new RoadNetworkV2(256);
            var request = new RoadBuildRequest { Curve = Line(20, 40, 160, 40), Budget = 1 };
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out var plan));
            Assert.Equal(RoadBuildFailure.InsufficientFunds, plan.Failure);
            request.Budget = null;
            request.Obstacles = new SpatialHash2D(256, 16);
            Assert.True(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            request.Obstacles.Insert(new EntityId(0, 1), new Bounds2D(70, 39, 71, 41));
            Assert.False(RoadBuilderV2.CommitRoad(n, null, plan, out _));
            Assert.Equal(0, n.NodeCount);
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked, plan.Failure);
            request.Curve = Line(0, 2, 240, 2);
            Assert.False(RoadBuilderV2.QuoteRoad(n, null, request, out plan));
            Assert.Equal(RoadBuildFailure.OutOfBounds, plan.Failure);
        }

        [Fact]
        public void UpgradePreservesCurvedEdgeHandle()
        {
            var n = new RoadNetworkV2();
            var id = Existing(n, new CubicBezier3D(P(20, 40), P(65, 30), P(90, 60), P(140, 70)));
            Assert.True(RoadBuilderV2.TryUpgradeEdge(n, id, RoadKind.Avenue, out _));
            n.TryGetEdge(id, out var e); Assert.Equal(RoadKind.Avenue, e.Kind);
            Assert.True(n.Undo()); n.TryGetEdge(id, out e); Assert.Equal(RoadKind.Street, e.Kind);
        }

        [Fact]
        public void SnapPrioritiesReleaseRadiiAndAllocation()
        {
            var n = new RoadNetworkV2(); Existing(n, Line(30, 30, 140, 30));
            var s = new RoadSnapEngine();
            Assert.Equal(RoadSnapKind.Node, s.Snap(n, new Vec2(34, 31)).Kind);
            Assert.Equal(RoadSnapKind.Node, s.Snap(n, new Vec2(37, 31)).Kind);
            Assert.Equal(RoadSnapKind.Edge, s.Snap(n, new Vec2(42, 31)).Kind);
            var anchor = P(210, 210); var dir = new Vec2(1, 0);
            Assert.Equal(RoadSnapKind.Orthogonal, s.Snap(n, new Vec2(211, 290), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.Straight, s.Snap(n, new Vec2(260, 211), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.ParallelOffset, s.Snap(n, new Vec2(90, 67), anchor, dir).Kind);
            Assert.Equal(RoadSnapKind.Guideline, s.Snap(n, new Vec2(30, 58)).Kind);
            Cycle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) Cycle();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, bytes);
            void Cycle()
            {
                s.Snap(n, new Vec2(30, 58)); s.Snap(n, new Vec2(90, 67), anchor, dir);
                s.Snap(n, new Vec2(70, 32)); s.Snap(n, new Vec2(31, 30));
            }
        }

        [Fact]
        public void TrumpetInterchangeQuotesCommitsUndoRedoAndRejectsWaterOrOutOfBounds()
        {
            var terrain = new ContinuousHeightmap(257, 4); // 1024m x 1024m flat land
            var network = new RoadNetworkV2(terrain.WorldSize);
            var center = new Vec2(512, 512);

            // Quote only does not mutate network
            Assert.True(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, center, 0.25f, true, out var quote), quote.Failure.ToString());
            Assert.True(quote.IsValid);
            Assert.Equal(RoadBuilderV2.TrumpetInterchangeCost, quote.EstimatedCost);
            Assert.Equal(10, quote.NewEdges.Count);
            Assert.Equal(0, network.EdgeCount);
            Assert.Equal(0, network.NodeCount);

            // Commit atomically + Undo/Redo cleanly
            Assert.True(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, center, 0.25f, false, out var plan, out var undo), plan.Failure.ToString());
            Assert.NotNull(undo);
            Assert.Equal(10, network.EdgeCount);
            Assert.Equal(8, network.NodeCount);

            Assert.True(undo.Undo());
            Assert.Equal(0, network.EdgeCount);
            Assert.Equal(0, network.NodeCount);
            var deltas = new List<HeightEdit>();
            terrain.ExtractHeightDeltas(deltas);
            Assert.Empty(deltas);

            Assert.True(undo.Redo());
            Assert.Equal(10, network.EdgeCount);
            Assert.Equal(8, network.NodeCount);

            // Out of bounds rejected
            Assert.False(RoadBuilderV2.TryPlaceTrumpetInterchange(network, terrain, new Vec2(40, 40), 0f, true, out var oob));
            Assert.Equal(RoadBuildFailure.OutOfBounds, oob.Failure);

            // Water rejected
            var waterTerrain = new ContinuousHeightmap(257, 4);
            for (int x = 110; x < 150; x++)
                for (int z = 110; z < 150; z++)
                    waterTerrain.SetHeight(x * waterTerrain.VertexResolution + z, -4f);
            var waterNet = new RoadNetworkV2(waterTerrain.WorldSize);
            Assert.False(RoadBuilderV2.TryPlaceTrumpetInterchange(waterNet, waterTerrain, center, 0f, false, out var wet, out var wetUndo));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked, wet.Failure);
            Assert.Null(wetUndo);
            Assert.Equal(0, waterNet.EdgeCount);
        }

        [Fact]
        public void CloverleafInterchangeQuotesCommitsUndoRedoAndRejectsWaterOrOutOfBounds()
        {
            var terrain = new ContinuousHeightmap(257, 4); // 1024m x 1024m flat land
            var network = new RoadNetworkV2(terrain.WorldSize);
            var center = new Vec2(512, 512);

            // Quote only does not mutate network
            Assert.True(RoadBuilderV2.TryPlaceCloverleafInterchange(network, terrain, center, 0.4f, true, out var quote), quote.Failure.ToString());
            Assert.True(quote.IsValid);
            Assert.Equal(RoadBuilderV2.CloverleafInterchangeCost, quote.EstimatedCost);
            Assert.Equal(22, quote.NewEdges.Count);
            Assert.Equal(0, network.EdgeCount);

            // Commit atomically + Undo/Redo cleanly
            Assert.True(RoadBuilderV2.TryPlaceCloverleafInterchange(network, terrain, center, 0.4f, false, out var plan, out var undo), plan.Failure.ToString());
            Assert.NotNull(undo);
            Assert.Equal(22, network.EdgeCount);
            Assert.Equal(16, network.NodeCount);

            Assert.True(undo.Undo());
            Assert.Equal(0, network.EdgeCount);
            Assert.Equal(0, network.NodeCount);
            var deltas = new List<HeightEdit>();
            terrain.ExtractHeightDeltas(deltas);
            Assert.Empty(deltas);

            Assert.True(undo.Redo());
            Assert.Equal(22, network.EdgeCount);
            Assert.Equal(16, network.NodeCount);

            // Out of bounds rejected
            Assert.False(RoadBuilderV2.TryPlaceCloverleafInterchange(network, terrain, new Vec2(50, 50), 0f, true, out var oob));
            Assert.Equal(RoadBuildFailure.OutOfBounds, oob.Failure);

            // Water rejected
            var waterTerrain = new ContinuousHeightmap(257, 4);
            for (int x = 115; x < 145; x++)
                for (int z = 115; z < 145; z++)
                    waterTerrain.SetHeight(x * waterTerrain.VertexResolution + z, -4f);
            var waterNet = new RoadNetworkV2(waterTerrain.WorldSize);
            Assert.False(RoadBuilderV2.TryPlaceCloverleafInterchange(waterNet, waterTerrain, center, 0f, false, out var wet, out var wetUndo));
            Assert.Equal(RoadBuildFailure.ObstacleBlocked, wet.Failure);
            Assert.Null(wetUndo);
            Assert.Equal(0, waterNet.EdgeCount);
        }
    }
}
