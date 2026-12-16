using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class Wave3HighwayAndOutsideConnTests
    {
        private static Vec3 P(float x, float z, float y = 0f) => new Vec3(x, y, z);
        private static CubicBezier3D Line(float x0, float z0, float x1, float z1, float y = 0f) =>
            CubicBezier3D.Line(P(x0, z0, y), P(x1, z1, y));

        [Fact]
        public void OneWayHighwayProfileSupports2To4LanesAndPreservesTwoWayHighwayDefaults()
        {
            // Existing two-way Highway (4/6 lanes) and HighwayRamp (1/2 lanes) remain 100% unchanged.
            var defaultHw = RoadProfile.Get(RoadKind.Highway);
            Assert.Equal(4, defaultHw.Lanes.Length);
            Assert.False(defaultHw.IsOneWay);
            Assert.Equal(1.5f, defaultHw.MedianHalfWidth);
            Assert.Equal(100f, defaultHw.SpeedLimit);
            Assert.Equal(0f, defaultHw.SidewalkWidth);
            Assert.False(defaultHw.AllowsZoning);
            Assert.False(defaultHw.Lanes[0].Forward);
            Assert.True(defaultHw.Lanes[3].Forward);

            var sixLaneHw = RoadProfile.Get(RoadKind.Highway, RoadProfile.EncodeLaneFlags(0, 6, false));
            Assert.Equal(6, sixLaneHw.Lanes.Length);
            Assert.False(sixLaneHw.IsOneWay);

            var ramp1 = RoadProfile.Get(RoadKind.HighwayRamp);
            Assert.Equal(1, ramp1.Lanes.Length);
            Assert.True(ramp1.IsOneWay);
            Assert.Equal(50f, ramp1.SpeedLimit);

            // One-Way Highway: 2, 3, and 4 lanes; 100 km/h; no sidewalk; no zoning; no center median; all lanes forward.
            for (int lanes = 2; lanes <= 4; lanes++)
            {
                byte flags = RoadProfile.EncodeOneWayHighwayFlags(lanes);
                Assert.True(RoadProfile.IsOneWayHighway(RoadKind.Highway, flags));
                Assert.Equal(lanes, RoadProfile.LaneCountOf(RoadKind.Highway, flags));

                var profile = RoadProfile.Get(RoadKind.Highway, flags);
                Assert.Equal(RoadKind.Highway, profile.Kind);
                Assert.Equal(lanes, profile.Lanes.Length);
                Assert.True(profile.IsOneWay);
                Assert.Equal(100f, profile.SpeedLimit);
                Assert.Equal(0f, profile.SidewalkWidth);
                Assert.Equal(0f, profile.MedianHalfWidth);
                Assert.False(profile.AllowsZoning);
                for (int i = 0; i < profile.Lanes.Length; i++)
                {
                    Assert.True(profile.Lanes[i].Forward);
                    Assert.Equal(RoadLaneAgents.AllVehicles, profile.Lanes[i].AllowedAgents);
                }
            }

            // Connects cleanly with HighwayRamp via RoadBuilderV2.
            var net = new RoadNetworkV2(512);
            byte oneWay3Flags = RoadProfile.EncodeOneWayHighwayFlags(3);
            var hwEdge = net.AddEdge(net.AddNode(P(40, 200)), net.AddNode(P(440, 200)),
                Line(40, 200, 440, 200), RoadKind.Highway, RoadElevationMode.Ground, oneWay3Flags);
            var rampReq = new RoadBuildRequest
            {
                Curve = Line(200, 200, 280, 240),
                Kind = RoadKind.OneWay,
                StartSplitEdge = hwEdge
            };
            Assert.False(RoadBuilderV2.QuoteRoad(net, null, rampReq, out var wrongSide));
            Assert.Equal(RoadBuildFailure.RampWrongDirection, wrongSide.Failure);

            rampReq.Curve = Line(200, 200, 280, 160);
            Assert.True(RoadBuilderV2.QuoteRoad(net, null, rampReq, out var rampPlan), rampPlan.Failure.ToString());
            Assert.Equal(RoadKind.HighwayRamp, rampPlan.BuiltKind);
            Assert.True(RoadBuilderV2.CommitRoad(net, null, rampPlan, out _));
        }

        [Fact]
        public void ParallelRoadToolQuotesCommitsBothOffsetRoadsAndSingleUndoRemovesBoth()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++)
                terrain.SetHeight(i, 2f);
            var net = new RoadNetworkV2(terrain.WorldSize);

            byte oneWayFlags = RoadProfile.EncodeOneWayHighwayFlags(3);
            var req = new RoadBuildRequest
            {
                Curve = Line(80, 200, 320, 200, 2f),
                Kind = RoadKind.Highway,
                LaneFlags = oneWayFlags
            };

            // Out-of-range spacing rejected.
            Assert.False(RoadBuilderV2.QuoteParallelRoad(net, terrain, req, 4f, true, out _));
            Assert.False(RoadBuilderV2.QuoteParallelRoad(net, terrain, req, 40f, true, out _));

            // Opposite-direction parallel pair with 16m spacing.
            Assert.True(RoadBuilderV2.QuoteParallelRoad(net, terrain, req, 16f, oppositeDirection: true, out var plan));
            Assert.True(plan.IsValid);
            Assert.Equal(16f, plan.Spacing);
            Assert.True(plan.OppositeDirection);
            Assert.True(plan.EstimatedCost > 0);
            Assert.True(RoadBuilderV2.CommitParallelRoad(net, terrain, plan, out var undo));
            Assert.Equal(2, net.EdgeCount);
            Assert.Equal(4, net.NodeCount);

            var edgeIds = new List<EntityId>();
            net.CopyEdgeIds(edgeIds);
            Assert.Equal(2, edgeIds.Count);
            Assert.True(net.TryGetEdge(edgeIds[0], out var e0));
            Assert.True(net.TryGetEdge(edgeIds[1], out var e1));
            Assert.True(RoadProfile.IsOneWayHighway(e0.Kind, e0.LaneFlags));
            Assert.True(RoadProfile.IsOneWayHighway(e1.Kind, e1.LaneFlags));

            // Verify 16m lateral separation and opposite travel directions.
            float zDiff = System.MathF.Abs(e0.Curve.Evaluate(0.5f).Z - e1.Curve.Evaluate(0.5f).Z);
            Assert.InRange(zDiff, 15.5f, 16.5f);
            float dirDot = Vec3.Dot(e0.Curve.Tangent(0.5f).Normalized, e1.Curve.Tangent(0.5f).Normalized);
            Assert.True(dirDot < -0.99f, $"Expected opposite directions, got dot={dirDot}");

            // Single Undo removes BOTH parallel roads cleanly; Redo restores both.
            Assert.True(undo.Undo());
            Assert.Equal(0, net.EdgeCount);
            Assert.Equal(0, net.NodeCount);

            Assert.True(undo.Redo());
            Assert.Equal(2, net.EdgeCount);
            Assert.Equal(4, net.NodeCount);

            // Same-direction parallel pair with enough space for both three-lane roadbeds.
            Assert.True(undo.Undo());
            Assert.True(RoadBuilderV2.QuoteParallelRoad(net, terrain, req, 16f, oppositeDirection: false, out var samePlan));
            Assert.True(RoadBuilderV2.CommitParallelRoad(net, terrain, samePlan, out var sameUndo));
            edgeIds.Clear();
            net.CopyEdgeIds(edgeIds);
            Assert.Equal(2, edgeIds.Count);
            net.TryGetEdge(edgeIds[0], out e0);
            net.TryGetEdge(edgeIds[1], out e1);
            float sameDot = Vec3.Dot(e0.Curve.Tangent(0.5f).Normalized, e1.Curve.Tangent(0.5f).Normalized);
            Assert.True(sameDot > 0.99f, $"Expected same directions, got dot={sameDot}");
            Assert.True(sameUndo.Undo());
            Assert.Equal(0, net.EdgeCount);
        }

        [Fact]
        public void DraggingHighwayOrRailToValidMapEdgeAutomaticallyCreatesMapGateNode()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int x = 0; x < terrain.VertexResolution; x++)
            for (int z = 0; z < terrain.VertexResolution; z++)
                terrain.SetHeight(x * terrain.VertexResolution + z, z < 16 ? -3f : 2f);

            var roads = new RoadNetworkV2(terrain.WorldSize);

            // Drag a two-way Highway to the east map boundary (valid land).
            var hwReq = new RoadBuildRequest
            {
                Curve = Line(300, 256, terrain.WorldSize - 8f, 256, 2f),
                Kind = RoadKind.Highway
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, hwReq, out var hwPlan));
            Assert.False(hwPlan.StartCreatesMapGate);
            Assert.True(hwPlan.EndCreatesMapGate);
            Assert.True(hwPlan.CreatesMapGate);
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, hwPlan, out _));

            var nodeIds = new List<EntityId>();
            roads.CopyNodeIds(nodeIds);
            int highwayGates = 0;
            for (int i = 0; i < nodeIds.Count; i++)
                if (roads.TryGetNode(nodeIds[i], out var node) && node.IsMapGate) highwayGates++;
            Assert.Equal(1, highwayGates);

            // Drag a One-Way Highway to the west map boundary (valid land) -> creates a second map gate.
            var owReq = new RoadBuildRequest
            {
                Curve = Line(200, 320, 4f, 320, 2f),
                Kind = RoadKind.Highway,
                LaneFlags = RoadProfile.EncodeOneWayHighwayFlags(2)
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, terrain, owReq, out var owPlan));
            Assert.True(owPlan.EndCreatesMapGate);
            Assert.True(RoadBuilderV2.CommitRoad(roads, terrain, owPlan, out _));

            nodeIds.Clear();
            roads.CopyNodeIds(nodeIds);
            highwayGates = 0;
            for (int i = 0; i < nodeIds.Count; i++)
                if (roads.TryGetNode(nodeIds[i], out var node) && node.IsMapGate) highwayGates++;
            Assert.Equal(2, highwayGates);

            // Underwater boundary point is NOT a valid map gate.
            Assert.False(RoadBuilderV2.IsValidMapGatePoint(P(256, 8, -3f), terrain.WorldSize, terrain));

            // Rail track reaching a valid map boundary registers as a rail MapGate.
            var rails = new RailNetworkV2(terrain.WorldSize);
            var interior = rails.AddNode(P(256, 200, 2f));
            var boundary = rails.AddNode(P(terrain.WorldSize - 6f, 200, 2f));
            rails.AddEdge(interior, boundary, Line(256, 200, terrain.WorldSize - 6f, 200, 2f));
            Assert.True(rails.TryGetNode(interior, out var intNode));
            Assert.True(rails.TryGetNode(boundary, out var bndNode));
            Assert.False(intNode.IsMapGate);
            Assert.True(bndNode.IsMapGate);

            var railGates = new List<EntityId>();
            rails.CopyMapGateNodeIds(railGates);
            Assert.Single(railGates);
            Assert.Equal(boundary, railGates[0]);
            Assert.False(rails.IsBoundaryPosition(P(256, 8, -3f), terrain));
        }

        [Fact]
        public void FreightLogisticsDispatchesHighwayImportAndExportTrucksThroughMapGate()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++)
                terrain.SetHeight(i, 2f);

            var roads = new RoadNetworkV2(terrain.WorldSize);
            var gateNode = roads.AddNode(P(8, 200, 2f), hasTrafficLight: false, isMapGate: true);
            var midNode = roads.AddNode(P(160, 200, 2f));
            var endNode = roads.AddNode(P(320, 200, 2f));
            roads.AddEdge(gateNode, midNode, Line(8, 200, 160, 200, 2f), RoadKind.Highway);
            var streetEdge = roads.AddEdge(midNode, endNode, Line(160, 200, 320, 200, 2f), RoadKind.Street);

            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var factoryId = new EntityId(1, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = factoryId,
                Type = CellType.Industrial,
                Model = BuildingModel.Factory,
                Level = 1,
                Height = 8,
                Width = 12,
                Depth = 12,
                Position = P(240, 214, 2f),
                Footprint = Obb2D.FromAngle(new Vec2(240, 214), 6, 6, 0),
                Access = new RoadAccessPoint
                {
                    EdgeId = streetEdge,
                    Distance = 80f,
                    Side = 1,
                    RoadPoint = P(240, 200, 2f),
                    OutwardNormal = new Vec3(0, 0, 1)
                }
            });

            var lanes = new LaneGraph();
            lanes.Build(roads);
            var fleet = new VehicleSimulationV2(roads, lanes, new TrafficSignalSystemV2(roads, lanes));
            var rails = new RailNetworkV2(terrain.WorldSize);
            var freight = new FreightLogisticsV2(buildings, lanes, fleet, rails);

            // Export via highway map gate (also triggered automatically by DispatchCargo when only a highway gate exists).
            int dispatched = freight.DispatchCargo();
            Assert.True(dispatched >= 1);
            Assert.Contains(freight.Active, j => j.IsHighwayGate && !j.IsImport);

            for (int step = 0; step < 600 && freight.ExportedUnits == 0; step++)
            {
                freight.Step(0.1f);
                fleet.Step(0.1f);
            }
            Assert.True(freight.ExportedUnits > 0, "Expected highway export truck to exit through MapGate and record ExportedUnits.");

            // Import via highway map gate: MapGate -> Factory -> unload -> exit via MapGate.
            var importJob = freight.ImportByHighway(factoryId, 16);
            Assert.NotNull(importJob);
            Assert.True(importJob.IsHighwayGate);
            Assert.True(importJob.IsImport);

            for (int step = 0; step < 900 && freight.ImportedUnits == 0; step++)
            {
                freight.Step(0.1f);
                fleet.Step(0.1f);
            }
            Assert.Equal(16, freight.ImportedUnits);
        }

        [Fact]
        public void RegionalPassengerTrainsArriveFromRailMapGateAndDepartBack()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++)
                terrain.SetHeight(i, 2f);

            var roads = new RoadNetworkV2(terrain.WorldSize);
            var streetEdge = roads.AddEdge(roads.AddNode(P(80, 200, 2f)), roads.AddNode(P(400, 200, 2f)),
                Line(80, 200, 400, 200, 2f), RoadKind.Street);

            var rails = new RailNetworkV2(terrain.WorldSize);
            var gateNode = rails.AddNode(P(8, 220, 2f));
            var stationNode = rails.AddNode(P(240, 220, 2f));
            Assert.True(rails.TryGetNode(gateNode, out var gn) && gn.IsMapGate);
            rails.AddEdge(gateNode, stationNode, Line(8, 220, 240, 220, 2f), isDoubleTrack: true);

            var buildings = new BuildingManagerV2(roads, terrain, 500000);
            var stationId = new EntityId(10, 1);
            buildings.RestoreBuilding(new BuildingEntity
            {
                Id = stationId,
                Type = CellType.CivicService,
                Model = BuildingModel.RailStation,
                Level = 1,
                Height = 8,
                Width = 20,
                Depth = 12,
                Position = P(240, 212, 2f),
                Footprint = Obb2D.FromAngle(new Vec2(240, 212), 10, 6, 0),
                Access = new RoadAccessPoint
                {
                    EdgeId = streetEdge,
                    Distance = 160f,
                    Side = 1,
                    RoadPoint = P(240, 200, 2f),
                    OutwardNormal = new Vec3(0, 0, 1)
                }
            });

            var economy = new CityEconomyV2(buildings);
            var city = new RestoredCityV2(economy, MapSpec.Classic, rails, null, null, default);
            var ops = new TransitOperationsV2(city);
            var ambient = new AmbientTrafficV2(buildings, city.Lanes,
                new VehicleSimulationV2(roads, city.Lanes, new TrafficSignalSystemV2(roads, city.Lanes)));

            for (int step = 0; step < 800 && (ops.RegionalTrainArrivals == 0 || ops.RegionalTrainDepartures == 0); step++)
            {
                ops.Step(0.1f, 720f);
                rails.StepTrains(0.1f);
            }
            ambient.SyncTransitDemand(ops);

            Assert.True(ops.RegionalTrainArrivals >= 1, "Expected at least one regional train arrival from rail MapGate.");
            Assert.True(ops.RegionalPassengersArrived >= 45);
            Assert.True(ops.Delivered(TransitModeV2.RailPassenger) >= 45);
            Assert.True(ops.RegionalTrainDepartures >= 1, "Expected regional train to depart back to rail MapGate.");
            Assert.True(ops.RegionalPassengersDeparted > 0);
            Assert.Equal(ops.RegionalTrainArrivals, ambient.RegionalRailArrivals);
            Assert.Equal(ops.RegionalPassengersArrived, ambient.RegionalRailPassengers);
        }
    }
}
