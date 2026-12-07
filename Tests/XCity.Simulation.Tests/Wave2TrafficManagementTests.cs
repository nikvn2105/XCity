using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Simulation.Tests
{
    public sealed class Wave2TrafficManagementTests
    {
        private static (RoadNetworkV2 Roads, EntityId Center, EntityId West, EntityId East, EntityId South, EntityId North)
            BuildFourWay(bool trafficLight, RoadKind ewKind = RoadKind.Street, RoadKind nsKind = RoadKind.Street,
                RoadEditFlags southFlags = RoadEditFlags.None, byte ewLaneFlags = 0, byte nsLaneFlags = 0)
        {
            var roads = new RoadNetworkV2(512f);
            var center = roads.AddNode(new Vec3(200, 0, 200), hasTrafficLight: trafficLight);
            var wNode = roads.AddNode(new Vec3(140, 0, 200));
            var eNode = roads.AddNode(new Vec3(260, 0, 200));
            var sNode = roads.AddNode(new Vec3(200, 0, 140));
            var nNode = roads.AddNode(new Vec3(200, 0, 260));

            var west = roads.AddEdge(wNode, center, CubicBezier3D.Line(new Vec3(140, 0, 200), new Vec3(200, 0, 200)), ewKind, laneFlags: ewLaneFlags);
            var east = roads.AddEdge(center, eNode, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(260, 0, 200)), ewKind, laneFlags: ewLaneFlags);
            var south = roads.AddEdge(sNode, center, CubicBezier3D.Line(new Vec3(200, 0, 140), new Vec3(200, 0, 200)), nsKind, laneFlags: nsLaneFlags, editFlags: southFlags);
            var north = roads.AddEdge(center, nNode, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(200, 0, 260)), nsKind, laneFlags: nsLaneFlags);
            return (roads, center, west, east, south, north);
        }

        private static List<EdgeLane> IncomingLanesForEdge(LaneGraph graph, EntityId edgeId, EntityId toNode)
        {
            var list = new List<EdgeLane>();
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var lane = graph.EdgeLanes[i];
                if (lane.EdgeId == edgeId && lane.ToNode == toNode) list.Add(lane);
            }
            return list;
        }

        private static bool HasConnectorToEdge(LaneGraph graph, LaneId fromLane, EntityId targetEdge)
        {
            for (int i = 0; i < graph.Connectors.Count; i++)
            {
                var c = graph.Connectors[i];
                if (c.Incoming == fromLane && graph.EdgeLanes[c.Outgoing.Index].EdgeId == targetEdge)
                    return true;
            }
            return false;
        }

        [Fact]
        public void LaneArrows_FilterOutForbiddenTurns_AndAllowPermittedTurns()
        {
            var (roads, center, west, east, south, north) = BuildFourWay(
                trafficLight: false,
                ewKind: RoadKind.Street,
                nsKind: RoadKind.Street,
                ewLaneFlags: RoadProfile.EncodeLaneFlags(0, 4, false),
                nsLaneFlags: RoadProfile.EncodeLaneFlags(0, 4, false));

            var graph = new LaneGraph();
            graph.Build(roads);

            var southIn = IncomingLanesForEdge(graph, south, center);
            Assert.Equal(2, southIn.Count);

            // Default (All): south incoming lanes can reach straight (north), left (west), and right (east).
            bool anyStraight = false, anyLeft = false, anyRight = false;
            foreach (var l in southIn)
            {
                if (HasConnectorToEdge(graph, l.Id, north)) anyStraight = true;
                if (HasConnectorToEdge(graph, l.Id, west)) anyLeft = true;
                if (HasConnectorToEdge(graph, l.Id, east)) anyRight = true;
            }
            Assert.True(anyStraight && anyLeft && anyRight);

            // Restrict both incoming lanes on south edge to Straight only.
            int versionBefore = roads.Version;
            foreach (var l in southIn)
                Assert.True(roads.SetLaneTurnMask(south, l.LaneIndex, LaneTurnMask.Straight));
            Assert.True(roads.Version > versionBefore);

            graph.Build(roads);
            southIn = IncomingLanesForEdge(graph, south, center);
            foreach (var l in southIn)
            {
                Assert.True(HasConnectorToEdge(graph, l.Id, north));
                Assert.False(HasConnectorToEdge(graph, l.Id, west));
                Assert.False(HasConnectorToEdge(graph, l.Id, east));
            }

            // Snapshot capture/restore round-trip for lane turn masks.
            var saved = roads.CaptureLaneTurnMasks();
            Assert.Equal(2, saved.Length);
            foreach (var l in southIn)
                roads.SetLaneTurnMask(south, l.LaneIndex, LaneTurnMask.All);
            Assert.Empty(roads.CaptureLaneTurnMasks());

            roads.RestoreLaneTurnMasks(saved);
            foreach (var l in southIn)
                Assert.Equal(LaneTurnMask.Straight, roads.GetLaneTurnMask(south, l.LaneIndex));

            // Restrict inner lane to Left only, outer lane to Right only.
            roads.SetLaneTurnMask(south, southIn[0].LaneIndex, LaneTurnMask.Left);
            roads.SetLaneTurnMask(south, southIn[1].LaneIndex, LaneTurnMask.Right);
            graph.Build(roads);
            southIn = IncomingLanesForEdge(graph, south, center);

            bool hasLeftAfter = false, hasRightAfter = false, hasStraightAfter = false;
            foreach (var l in southIn)
            {
                if (HasConnectorToEdge(graph, l.Id, west)) hasLeftAfter = true;
                if (HasConnectorToEdge(graph, l.Id, east)) hasRightAfter = true;
                if (HasConnectorToEdge(graph, l.Id, north)) hasStraightAfter = true;
            }
            Assert.True(hasLeftAfter);
            Assert.True(hasRightAfter);
            Assert.False(hasStraightAfter);
        }

        [Fact]
        public void YieldSign_PassesWithoutStopping_WhenPriorityRoadIsEmpty()
        {
            var (roads, center, _, _, south, north) = BuildFourWay(
                trafficLight: false,
                southFlags: RoadEditFlags.YieldEnd);

            Assert.True(roads.TryGetEdge(south, out var southEdge));
            Assert.True(southEdge.HasYieldEnd);
            Assert.False(southEdge.HasYieldStart);
            Assert.True(southEdge.HasYieldAt(center));

            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);
            var sim = new VehicleSimulationV2(roads, graph, signals);

            var route = new List<LaneId>();
            var startLane = IncomingLanesForEdge(graph, south, center)[0];
            EdgeLane endLane = null;
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var l = graph.EdgeLanes[i];
                if (l.EdgeId == north && l.FromNode == center) { endLane = l; break; }
            }
            Assert.NotNull(endLane);
            Assert.True(graph.FindVehiclePath(startLane.Id, endLane.Id, RoadLaneAgents.Car, route));

            var carId = sim.Spawn(VehicleRole.Car, route, distance: 5f);
            Assert.True(carId.IsValid);

            // Accelerate up to cruising speed, then track min speed while approaching & entering the junction.
            bool enteredConnector = false;
            bool reachedSpeed = false;
            float minSpeedAfterAccel = float.PositiveInfinity;
            for (int step = 0; step < 200; step++)
            {
                sim.Step(0.05f);
                Assert.True(sim.TryGetVehicle(carId, out var v));
                if (v.Speed > 5f) reachedSpeed = true;
                if (reachedSpeed && !enteredConnector)
                    minSpeedAfterAccel = MathF.Min(minSpeedAfterAccel, v.Speed);
                if (v.CurrentLane.IsConnector)
                {
                    enteredConnector = true;
                    break;
                }
            }

            Assert.True(enteredConnector, "Yield vehicle should enter the empty junction.");
            Assert.True(minSpeedAfterAccel > 4f, $"Yield vehicle should roll through smoothly when priority road is empty, but slowed to {minSpeedAfterAccel:F2} m/s.");
        }

        [Fact]
        public void YieldSign_YieldsWhenPriorityVehicleIsWithin16m()
        {
            var (roads, center, west, east, south, north) = BuildFourWay(
                trafficLight: false,
                southFlags: RoadEditFlags.YieldEnd);

            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);
            var sim = new VehicleSimulationV2(roads, graph, signals);

            var southStart = IncomingLanesForEdge(graph, south, center)[0];
            var westStart = IncomingLanesForEdge(graph, west, center)[0];
            EdgeLane northEnd = null, eastEnd = null;
            for (int i = 0; i < graph.EdgeLanes.Count; i++)
            {
                var l = graph.EdgeLanes[i];
                if (l.EdgeId == north && l.FromNode == center) northEnd = l;
                if (l.EdgeId == east && l.FromNode == center) eastEnd = l;
            }
            Assert.NotNull(northEnd);
            Assert.NotNull(eastEnd);

            var yieldRoute = new List<LaneId>();
            var priorityRoute = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(southStart.Id, northEnd.Id, RoadLaneAgents.Car, yieldRoute));
            Assert.True(graph.FindVehiclePath(westStart.Id, eastEnd.Id, RoadLaneAgents.Car, priorityRoute));

            // Place yield vehicle close to stop line (remaining ~12m) and priority vehicle ~12m from junction.
            var yieldCar = sim.Spawn(VehicleRole.Car, yieldRoute, distance: MathF.Max(1f, southStart.Length - 12f));
            var priorityCar = sim.Spawn(VehicleRole.Car, priorityRoute, distance: MathF.Max(1f, westStart.Length - 12f));
            Assert.True(yieldCar.IsValid);
            Assert.True(priorityCar.IsValid);

            int priorityEnteredStep = -1;
            int yieldEnteredStep = -1;
            for (int step = 0; step < 300; step++)
            {
                sim.Step(0.05f);
                if (priorityEnteredStep < 0 && sim.TryGetVehicle(priorityCar, out var pv) &&
                    (pv.CurrentLane.IsConnector || pv.CurrentLane == eastEnd.Id))
                    priorityEnteredStep = step;
                if (yieldEnteredStep < 0 && sim.TryGetVehicle(yieldCar, out var yv) &&
                    (yv.CurrentLane.IsConnector || yv.CurrentLane == northEnd.Id))
                    yieldEnteredStep = step;
                if (priorityEnteredStep >= 0 && yieldEnteredStep >= 0) break;
            }

            Assert.True(priorityEnteredStep >= 0, "Priority vehicle must enter the junction.");
            Assert.True(yieldEnteredStep >= 0, "Yield vehicle must eventually enter after priority clears.");
            Assert.True(priorityEnteredStep < yieldEnteredStep,
                $"Priority vehicle (step {priorityEnteredStep}) must enter before yielding vehicle (step {yieldEnteredStep}).");
        }

        [Fact]
        public void SignalPhaseConfig_SplitLeftTurn_CreatesDedicatedLeftPhases()
        {
            var (roads, center, _, _, _, _) = BuildFourWay(trafficLight: true);
            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph);

            int autoPhases = signals.GetPhaseCount(center);
            Assert.True(autoPhases >= 2);
            Assert.Equal(SignalPhaseMode.Auto, signals.GetJunctionSignalConfig(center).Mode);

            Assert.True(signals.SetJunctionSignalConfig(center, SignalPhaseMode.SplitLeftTurn, 9f, 5f));
            var cfg = signals.GetJunctionSignalConfig(center);
            Assert.Equal(SignalPhaseMode.SplitLeftTurn, cfg.Mode);
            Assert.Equal(9f, cfg.GreenA);
            Assert.Equal(5f, cfg.GreenB);

            int splitPhases = signals.GetPhaseCount(center);
            Assert.True(splitPhases >= 3, $"SplitLeftTurn should create separate through and left-turn phases (split={splitPhases}).");

            // Verify no left-turn connector shares a phase with a non-left connector.
            var leftPhases = new HashSet<int>();
            var throughPhases = new HashSet<int>();
            for (int i = 0; i < graph.Connectors.Count; i++)
            {
                var c = graph.Connectors[i];
                if (c.NodeId != center) continue;
                var inLane = graph.EdgeLanes[c.Incoming.Index];
                var outLane = graph.EdgeLanes[c.Outgoing.Index];
                var inDir = new Vec2(inLane.EndTangent.X, inLane.EndTangent.Z).Normalized;
                var outDir = new Vec2(outLane.StartTangent.X, outLane.StartTangent.Z).Normalized;
                int phase = signals.GetConnectorPhase(c.Id);
                if (LaneGraph.ClassifyTurn(Vec2.Cross(inDir, outDir), Vec2.Dot(inDir, outDir)) == LaneTurnMask.Left)
                    leftPhases.Add(phase);
                else
                    throughPhases.Add(phase);
            }
            Assert.NotEmpty(leftPhases);
            Assert.NotEmpty(throughPhases);
            foreach (int lp in leftPhases)
                Assert.DoesNotContain(lp, throughPhases);

            // Snapshot export/import round-trip.
            var saved = signals.CaptureSignalConfigs();
            Assert.Single(saved);
            signals.SetJunctionSignalConfig(center, SignalPhaseMode.Auto, 7f, 7f);
            Assert.Equal(SignalPhaseMode.Auto, signals.GetJunctionSignalConfig(center).Mode);
            signals.RestoreSignalConfigs(saved);
            Assert.Equal(SignalPhaseMode.SplitLeftTurn, signals.GetJunctionSignalConfig(center).Mode);
            Assert.Equal(9f, signals.GetJunctionSignalConfig(center).GreenA);
            Assert.Equal(5f, signals.GetJunctionSignalConfig(center).GreenB);
        }

        [Fact]
        public void SignalPhaseConfig_PriorityMainAxis_RespectsCustomGreenDurations()
        {
            // East-West is a 4-lane Boulevard (main axis); North-South is a 2-lane Street (side road).
            var (roads, center, west, _, south, _) = BuildFourWay(
                trafficLight: true,
                ewKind: RoadKind.Boulevard,
                nsKind: RoadKind.Street,
                ewLaneFlags: RoadProfile.EncodeLaneFlags(0, 4, false),
                nsLaneFlags: RoadProfile.EncodeLaneFlags(0, 2, false));

            var graph = new LaneGraph();
            graph.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, graph, greenDuration: 7f);

            Assert.True(signals.SetJunctionSignalConfig(center, SignalPhaseMode.PriorityMainAxis, 12f, 4f));

            // Find one connector from the main axis (west -> phase 0), one from phase 1, and one from side street (south).
            LaneId mainConn = default, phase1Conn = default, sideConn = default;
            for (int i = 0; i < graph.Connectors.Count; i++)
            {
                var c = graph.Connectors[i];
                if (c.NodeId != center) continue;
                var inEdge = graph.EdgeLanes[c.Incoming.Index].EdgeId;
                if (!mainConn.IsValid && inEdge == west) mainConn = c.Id;
                if (!sideConn.IsValid && inEdge == south) sideConn = c.Id;
                if (!phase1Conn.IsValid && signals.GetConnectorPhase(c.Id) == 1) phase1Conn = c.Id;
            }
            Assert.True(mainConn.IsValid && phase1Conn.IsValid && sideConn.IsValid);
            Assert.Equal(0, signals.GetConnectorPhase(mainConn));
            Assert.NotEqual(0, signals.GetConnectorPhase(sideConn));

            // At t = 10s (past default 7s), main axis (GreenA = 12s) must still be Green.
            signals.Step(10f);
            Assert.Equal(SignalAspect.Green, signals.GetConnectorAspect(mainConn));
            Assert.Equal(SignalAspect.Red, signals.GetConnectorAspect(phase1Conn));

            // At t = 12.2s, main axis enters Yellow (12.0 .. 12.5).
            signals.Step(2.2f);
            Assert.Equal(SignalAspect.Yellow, signals.GetConnectorAspect(mainConn));

            // At t = 14.0s (Phase 1 starts at 12 + 0.5 + 1.0 = 13.5s), Phase 1 is Green.
            signals.Step(1.8f);
            Assert.Equal(SignalAspect.Red, signals.GetConnectorAspect(mainConn));
            Assert.Equal(SignalAspect.Green, signals.GetConnectorAspect(phase1Conn));

            // At t = 17.7s (Phase 1 GreenB = 4s ends at 17.5s), Phase 1 enters Yellow.
            signals.Step(3.7f);
            Assert.Equal(SignalAspect.Yellow, signals.GetConnectorAspect(phase1Conn));
        }
    }
}
