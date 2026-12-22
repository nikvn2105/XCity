#if XCITY_CAPTURE_PREVIEW
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using XCity.V2;
using EntityId = XCity.V2.EntityId;

namespace XCity
{
    public partial class XCityBootstrap
    {
        private IEnumerator CaptureRoadJoinEvidence()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += StopOnJunctionException;
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-xcityRoadJoinEvidence") + 1;
            string name = index < args.Length ? args[index] : "";
            string report = Path.Combine(_previewOutput, "evidence.txt");
            File.WriteAllText(report, $"case={name}\n");
            var capture = RunRoadJoinCase(name, Log);
            while (true)
            {
                bool next;
                try { next = capture.MoveNext(); }
                catch (Exception error)
                {
                    Log($"FAIL {error.Message}");
                    Debug.LogException(error);
                    Application.Quit(1);
                    yield break;
                }
                if (!next) break;
                yield return capture.Current;
            }
            Log("PASS");
            Application.logMessageReceived -= StopOnJunctionException;
            Application.Quit();

            void Log(string line)
            {
                File.AppendAllText(report, line + "\n");
                Debug.Log($"XCITY_ROAD_JOIN {name} {line}");
            }
        }

        private IEnumerator RunRoadJoinCase(string name, Action<string> log)
        {
            bool roundabout = name == "roundabout-small";
            bool merge = name == "highway-merge";
            bool oneWay = name == "oneway-body";
            bool overpass = name == "overpass";
            bool atGrade = name == "at-grade-control";
            bool avenue = name == "avenue-oblique";
            bool gap = name is "gap" or "gap-reverse" or "gap-straight" or "gap-shallow" or "gap-short" or "gap-grade";
            Expect(roundabout || merge || oneWay || overpass || atGrade || avenue || gap, "Unknown road join case.");

            var terrain = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(terrain.WorldSize);
            float Height(float x) => !gap ? 0 : name == "gap-grade" ? x * .04f : 5;
            if (gap)
                for (int i = 0; i < terrain.VertexResolution * terrain.VertexResolution; i++)
                    terrain.SetHeight(i, Height(i / terrain.VertexResolution * terrain.VertexSpacing));
            var center = new Vec3(240, Height(240), 240);
            var west = roads.AddNode(new Vec3(merge ? 40 : 105, Height(105), 240));
            var east = roads.AddNode(new Vec3(merge ? 460 : 375, Height(375), 240));
            float fromX = merge ? 50 : (avenue || oneWay ? 155 : 240);
            var from = new Vec3(fromX, 0, merge ? 180 : 155);
            var to = overpass || atGrade ? new Vec3(240, 0, 325) : center;
            EntityId original = default, hub = default;
            if (gap)
            {
                float shift = name switch { "gap-straight" => 0, "gap-shallow" => .3f, "gap-short" => .45f, _ => 1.35f };
                float run = name == "gap-short" ? 2 : 4;
                var span = new Vec3(run, Height(240 + run) - Height(240), shift);
                from = center - span * .5f;
                to = center + span * .5f;
                SeedRoad(west, roads.AddNode(from), RoadKind.Avenue);
                SeedRoad(roads.AddNode(to), east, RoadKind.Avenue);
                if (name == "gap-reverse") (from, to) = (to, from);
            }
            else if (roundabout)
            {
                hub = roads.AddNode(center);
                SeedRoad(hub, west, RoadKind.Avenue);
                SeedRoad(hub, east, RoadKind.Avenue);
                SeedRoad(hub, roads.AddNode(from), RoadKind.Avenue);
                SeedRoad(hub, roads.AddNode(new Vec3(240, 0, 325)), RoadKind.Avenue);
            }
            else
            {
                var kind = merge ? RoadKind.Highway : avenue ? RoadKind.Avenue : oneWay ? RoadKind.OneWay : RoadKind.Street;
                original = SeedRoad(west, east, kind);
            }
            var districts = new DistrictManagerV2(terrain.WorldSize);
            var buildings = new BuildingManagerV2(roads, terrain, 2_000_000, districts: districts);
            var city = new RestoredCityV2(new CityEconomyV2(buildings, districts), MapSpec.Classic,
                new RailNetworkV2(terrain.WorldSize), null, null, default);
            Expect(TryEnterV2(city, 0, name, false), "The road join fixture did not open.");
            _simSpeed = 0f;
            _quickBuildV2 = false;
            _roadSnapEnabled = true;
            _weatherPreview = WeatherKind.Sunny;
            _activeRoadType = oneWay || merge ? RoadType.OneWay : RoadType.Street;
            SelectTool(roundabout ? BuildTool.Roundabout : BuildTool.Road);
            if (gap)
            {
                _activeRoadType = RoadType.Avenue;
                _roadLanesV2 = 4;
                _liftV2 = _bendV2 = 0;
            }
            _camTarget = RoadRibbonRenderer.Vector(center);
            if (gap) _camTarget.x += 16f; // Keep both taps left of the review panel.
            _camDistance = gap ? 52f : roundabout ? 105f : 270f;
            _camPitch = 78f;
            _camYaw = 0f;
            _dayNight.SetMode(LightingMode.Day);
            UpdateCameraTransform();
            DrawWorldV2();
            yield return null;
            yield return new WaitForEndOfFrame();
            Frame("before.png");

            int version = roads.Version;
            int budget = city.Economy.AvailableFunds;
            if (roundabout)
            {
                Tap(center);
                Expect(_roundaboutNodeV2 == hub, "The roundabout tool picked the wrong junction.");
                PreviewClick(_roundaboutSizeBtnV2);
                PreviewClick(_roundaboutSizeBtnV2);
                Expect(_roundaboutRadiusV2 == RoadBuilderV2.RoundaboutSmallRadius, "Small radius was not selected.");
            }
            else
            {
                Tap(from);
                Expect(_waitingForEndV2, "First tap did not set a road anchor.");
                if (avenue)
                {
                    Tap(_startV2.Value);
                    Expect(!_waitingForEndV2 && !_startV2.HasValue && _reviewV2?.Open != true &&
                        roads.Version == version && city.Economy.AvailableFunds == budget,
                        "Tapping the active road anchor did not cancel the draft without changes.");
                    Tap(from);
                    Expect(_waitingForEndV2, "A new anchor could not be set after cancellation.");
                }
                if (overpass)
                {
                    for (int step = 0; step < 3; step++) PreviewClick(_raiseRoadV2);
                    Expect(_liftV2 == 6f, "The height control did not set a 6 m deck.");
                }
                yield return null;
                Tap(to);
            }

            var review = roundabout ? _roundaboutReviewV2 : _reviewV2;
            var plan = _roadPlanV2;
            log($"preview open={review?.Open} enabled={review?.Confirm.enabledSelf} quote={review?.Quote?.Replace('\n', ' ')}");
            if (roundabout) log(FormattableString.Invariant($"preview junction={_roundaboutNodeV2} radius={_roundaboutRadiusV2:F2}"));
            if (plan != null)
            {
                log(FormattableString.Invariant($"preview snap={_lastSnapKindV2} edge={_lastSnapEdgeV2} node={_lastSnapNodeV2} cuts={plan.SplitEdges.Count} pieces={plan.NewEdges.Count} length={plan.MeasuredLength:F2} cost={plan.EstimatedCost} failure={plan.Failure}"));
                foreach (var cut in plan.SplitEdges)
                    log(FormattableString.Invariant($"preview cut edge={cut.Edge} t={cut.T:F3}"));
            }
            DrawWorldV2();
            yield return null;
            yield return new WaitForEndOfFrame();
            Frame("preview.png");
            Expect(roads.Version == version && city.Economy.AvailableFunds == budget, "Preview changed the road graph or budget.");
            Expect(review?.Open == true && review.Confirm.enabledSelf, "The road quote cannot be confirmed.");
            if (!roundabout)
            {
                Expect(plan?.IsValid == true && _ghostV2 != null, "Road quote or preview mesh missing.");
                if (gap)
                    Expect(_startSnapV2.Kind == RoadSnapKind.Node && _lastSnapKindV2 == RoadSnapKind.Node &&
                        plan.SplitEdges.Count == 0 && plan.NewEdges.Count == 1, "Expected a single node-to-node road.");
                if (avenue || oneWay || merge)
                    Expect(_lastSnapKindV2 == RoadSnapKind.Edge && _lastSnapEdgeV2 == original, "The final tap did not snap to the seeded road body.");
                if (merge)
                    Expect(plan.NewEdges.Count == 3 && plan.HighwayExit == false, "The preview did not quote the three-piece entry taper.");
                if (overpass)
                    Expect(plan.SplitEdges.Count == 0 && plan.NewEdgeElevations.Contains(RoadElevationMode.Elevated),
                        "The elevated preview split the ground road or did not produce a deck.");
                if (atGrade)
                    Expect(plan.SplitEdges.Any(cut => cut.Edge == original), "The ground control did not preview a crossing cut.");
            }

            int price = roundabout ? RoadBuilderV2.QuoteRoundaboutCost(_roundaboutRadiusV2) : plan.EstimatedCost;
            PreviewClick(review.Confirm);
            log($"commit version={version}->{roads.Version} funds={budget}->{city.Economy.AvailableFunds} nodes={roads.NodeCount} edges={roads.EdgeCount}");
            DrawWorldV2();
            yield return null;
            yield return new WaitForEndOfFrame();
            Frame("commit.png");
            Expect(!review.Open && roads.Version != version && budget - city.Economy.AvailableFunds == price,
                "Confirm did not close the review and commit a paid road change.");

            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            foreach (var id in ids)
            {
                roads.TryGetNode(id, out var node);
                log($"node {id} {RoadJoinPosition(node.Position)} degree={roads.ConnectedEdges(id).Count}");
            }
            roads.CopyEdgeIds(ids);
            var edges = new List<RoadEdge>();
            foreach (var id in ids)
            {
                roads.TryGetEdge(id, out var edge);
                edges.Add(edge);
                log($"edge {edge.Id} {edge.StartNode}->{edge.EndNode} kind={edge.Kind} elevation={edge.Elevation} mid={RoadJoinPosition(edge.Curve.Evaluate(.5f))} flags={edge.EditFlags}");
            }

            if (gap)
            {
                _camYaw = 86f;
                _camTarget = RoadRibbonRenderer.Vector(center);
                Expect(edges.Count == 3 && roads.NodeCount == 4 && edges.All(edge => edge.Kind == RoadKind.Avenue &&
                    RoadProfile.Get(edge).Lanes.Length == 4 && edge.Elevation == RoadElevationMode.Ground),
                    "Expected three four-lane ground avenues.");
                foreach (string view in new[] { "top", "day", "night" })
                {
                    _camPitch = view == "top" ? 86f : 29f;
                    _camDistance = view == "top" ? 40f : 42f;
                    _dayNight.SetMode(view == "night" ? LightingMode.Night : LightingMode.Day);
                    SyncWeatherAndClock();
                    UpdateCameraTransform();
                    DrawWorldV2();
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    using var shot = new StarterPreviewCapture(_cam);
                    shot.Write(Path.Combine(_previewOutput, view + ".png"));
                }
            }
            var branch = edges.Single(edge => Near(roundabout ? edge.Curve.P3 : edge.Curve.P0, from) &&
                (!gap || Near(edge.Curve.P3, to)));
            EntityId south = roundabout ? branch.EndNode : branch.StartNode;
            var graph = new LaneGraph();
            graph.Build(roads, terrain);
            var probes = new RoadJoinProbes(graph, roads, _previewOutput, log);
            if (gap)
            {
                var snapshot = JsonUtility.ToJson(CitySnapshotV2.Capture(city));
                Expect(CitySnapshotV2.Restore(JsonUtility.FromJson<CitySnapshotV2>(snapshot), out var clone) ==
                    SnapshotLoadResult.Success, "Could not reload the joined road.");
                foreach (var id in new[] { branch.StartNode, branch.EndNode })
                {
                    var joint = JunctionSolver.SolveForRendering(roads, id);
                    var restored = JunctionSolver.SolveForRendering(clone.Roads, id);
                    Expect(restored.Kind == joint.Kind && restored.Arms.Length == 2, "Reload changed the join.");
                    log($"join {id} {joint.Kind} trims={joint.Arms[0].TrimDistance:F3},{joint.Arms[1].TrimDistance:F3}");
                }
                probes.Drive("forward", west, east, required: lane => lane.EdgeId == branch.Id);
                probes.Drive("reverse", east, west, required: lane => lane.EdgeId == branch.Id);
                probes.Walk("sidewalk", TerminalEdge(west).Id, west, TerminalEdge(east).Id, east);
            }
            else if (roundabout)
            {
                var ring = edges.Where(edge => JunctionSolver.TryGetRoundaboutCenter(roads, edge, out _)).ToArray();
                Expect(!roads.TryGetNode(hub, out _) && ring.Length == 4 && ring.All(edge =>
                    edge.Kind == RoadKind.OneWay && ring.Count(next => next.StartNode == edge.EndNode) == 1 &&
                    Mathf.Abs(CityWorldV2.Flat(edge.Curve.P0 - center).Length - RoadBuilderV2.RoundaboutSmallRadius) < .15f),
                    "Expected four directed arcs on the 14 m ring in place of the old node.");
                probes.Drive("entry-to-exit", south, east, required: lane => ring.Any(edge => edge.Id == lane.EdgeId));
                probes.Walk("between-arms", branch.Id, south, TerminalEdge(east).Id, east);
            }
            else if (overpass || atGrade)
            {
                var northEdge = edges.Single(edge => Near(edge.Curve.P3, to));
                var ground = TerminalEdge(west);
                if (overpass)
                {
                    Expect(edges.Count == 2 && ground.Id == original && ground.Elevation == RoadElevationMode.Ground &&
                        branch.Elevation == RoadElevationMode.Elevated &&
                        branch.Curve.Evaluate(.5f).Y - ground.Curve.Evaluate(.5f).Y >= 5.5f &&
                        !roads.ConnectedEdges(branch.StartNode).Contains(ground.Id) && !roads.ConnectedEdges(branch.EndNode).Contains(ground.Id),
                        "Expected independent ground and elevated alignments with at least 5.5 m vertical separation.");
                    probes.Drive("deck-through", south, northEdge.EndNode, minimumY: 5.5f);
                    probes.Drive("ground-through", west, east);
                    probes.Walk("deck-through", branch.Id, south, northEdge.Id, northEdge.EndNode, minimumY: 5.5f);
                    probes.Walk("ground-through", ground.Id, west, ground.Id, east);
                }
                else
                {
                    Expect(edges.Count == 4 && roads.ConnectedEdges(branch.EndNode).Count == 4,
                        "Expected a shared four-arm ground junction.");
                }
                probes.Drive("ground-to-crossing", west, northEdge.EndNode, expected: atGrade);
                probes.Drive("crossing-to-ground", northEdge.EndNode, west, expected: atGrade);
                probes.Walk("ground-to-crossing", ground.Id, west, northEdge.Id, northEdge.EndNode, expected: atGrade);
                probes.Walk("crossing-to-ground", northEdge.Id, northEdge.EndNode, ground.Id, west, expected: atGrade);
            }
            else if (merge)
            {
                var downstream = TerminalEdge(east);
                Expect(edges.Count(edge => edge.Kind == RoadKind.HighwayRamp) == 3 &&
                    edges.Count(edge => edge.Kind == RoadKind.Highway) == 2 &&
                    graph.Connectors.Any(connector =>
                        graph.EdgeLanes[connector.Outgoing.Index].EdgeId == downstream.Id &&
                        graph.EdgeLanes[connector.Outgoing.Index].Forward &&
                        !graph.EdgeLanes[connector.Outgoing.Index].RightAdjacentLane.IsValid &&
                        edges.Any(edge => edge.Kind == RoadKind.HighwayRamp && edge.Id == graph.EdgeLanes[connector.Incoming.Index].EdgeId)),
                    "Expected three ramp pieces merging into the forward outside highway lane.");
                probes.Drive("ramp-to-highway", south, east);
                probes.Drive("ramp-against-highway", south, west, expected: false);
                probes.Drive("highway-to-entry-ramp", east, south, expected: false);
                log($"pedestrian highway-and-ramp sidewalkEdges={graph.Sidewalks.Edges.Count}");
                Expect(graph.Sidewalks.Edges.Count == 0, "The highway entry unexpectedly created pedestrian access.");
            }
            else
            {
                Expect(edges.Count == 3 && roads.ConnectedEdges(branch.EndNode).Count == 3,
                    "Expected the branch and both halves to share a three-arm junction.");
                probes.Drive("branch-to-downstream", south, east);
                probes.Drive("branch-to-upstream", south, west, expected: false);
                probes.Drive("upstream-to-branch", west, south, expected: !oneWay);
                probes.Drive("mainline-through", west, east);
                if (oneWay)
                    Expect(graph.EdgeLanes.All(lane => lane.Forward), "A reverse lane was created on a OneWay edge.");
                else
                    probes.Drive("downstream-to-branch", east, south, expected: false);
                probes.Walk("branch-to-mainline", branch.Id, south, TerminalEdge(east).Id, east);
            }

            RoadEdge TerminalEdge(EntityId id) => edges.Single(edge => edge.StartNode == id || edge.EndNode == id);
            static bool Near(Vec3 actual, Vec3 target) => CityWorldV2.Flat(actual - target).LengthSq < 1f;

            EntityId SeedRoad(EntityId start, EntityId end, RoadKind kind)
            {
                roads.TryGetNode(start, out var a);
                roads.TryGetNode(end, out var b);
                return roads.AddEdge(start, end, CubicBezier3D.Line(a.Position, b.Position), kind);
            }

            void Frame(string file)
            {
                if (!gap) { WriteUiKitPreviewFrame(file); return; }
                using var shot = new StarterPreviewCapture(_cam);
                shot.Write(Path.Combine(_previewOutput, file));
            }

            void Tap(Vec3 point)
            {
                // Pick the sidewalk inside the node snap radius, clear of the other terminal's cap.
                if (gap) point += new Vec3(point.X < center.X ? -5 : 5, 0, 10.5f);
                var screen = _cam.WorldToScreenPoint(RoadRibbonRenderer.Vector(point));
                log(FormattableString.Invariant($"tap world={RoadJoinPosition(point)} screen=({screen.x:F1},{screen.y:F1})"));
                Expect(screen.z > 0 && screen.x >= 0 && screen.x < Screen.width && screen.y >= 0 &&
                    screen.y < Screen.height && !IsPointerOverUI(screen), "Fixture tap is outside the world viewport or over the HUD.");
                BeginWorldGestureV2(screen);
                EndWorldGestureV2(screen);
            }
        }

        private static string RoadJoinPosition(Vec3 point) =>
            FormattableString.Invariant($"({point.X:F3},{point.Y:F3},{point.Z:F3})");

        private sealed class RoadJoinProbes
        {
            private readonly LaneGraph _graph;
            private readonly RoadNetworkV2 _roads;
            private readonly string _output;
            private readonly Action<string> _log;
            private const float Step = .05f;
            private const int MaxSteps = 4800;
            private const string TraceHeader = "seconds,x,y,z";

            internal RoadJoinProbes(LaneGraph graph, RoadNetworkV2 roads, string output, Action<string> log) =>
                (_graph, _roads, _output, _log) = (graph, roads, output, log);

            internal void Drive(string label, EntityId from, EntityId to, bool expected = true,
                Predicate<EdgeLane> required = null, float minimumY = -1f)
            {
                var starts = _graph.EdgeLanes.Where(lane => lane.FromNode == from && (lane.AllowedAgents & RoadLaneAgents.Car) != 0).ToArray();
                var goals = _graph.EdgeLanes.Where(lane => lane.ToNode == to && (lane.AllowedAgents & RoadLaneAgents.Car) != 0).ToArray();
                var path = new List<LaneId>();
                foreach (var start in starts)
                foreach (var goal in goals)
                {
                    if (!_graph.FindVehiclePath(start.Id, goal.Id, RoadLaneAgents.Car, path)) continue;
                    _log($"vehicle {label} route={string.Join(" ", path.Select(DescribeLane))}");
                    Expect(expected, $"Unexpected vehicle path: {label}.");
                    Expect(required == null || path.Any(lane => !lane.IsConnector && required(_graph.EdgeLanes[lane.Index])),
                        $"Vehicle route {label} skipped a required road.");
                    var signals = new TrafficSignalSystemV2(_roads, _graph);
                    var fleet = new VehicleSimulationV2(_roads, _graph, signals);
                    var id = fleet.Spawn(VehicleRole.Car, path, destination: goal.Length * .95f);
                    Expect(id.IsValid, $"Could not spawn car: {label}.");
                    using var trace = Trace("vehicle", label);
                    bool sawConnector = false;
                    for (int step = 0; step <= MaxSteps && fleet.SampleVehiclePose(id, out var point, out _, out _); step++)
                    {
                        var car = fleet.GetVehicle(0);
                        sawConnector |= car.CurrentLane.IsConnector;
                        bool arrived = car.CurrentLane == goal.Id && car.Distance >= goal.Length * .8f;
                        if (step % 5 == 0 || arrived) Sample(trace, step, point);
                        Expect(point.Y >= minimumY, $"Car dropped below its deck: {label}.");
                        if (arrived)
                        {
                            Expect(sawConnector || !path.Any(lane => lane.IsConnector), $"Car skipped its junction: {label}.");
                            _log(FormattableString.Invariant($"vehicle {label} arrived t={step * Step:F2} travelled={car.Travelled:F2} connector={sawConnector}"));
                            return;
                        }
                        signals.Step(Step);
                        fleet.Step(Step);
                    }
                    throw new InvalidOperationException($"Car did not reach the destination lane: {label}.");
                }
                _log($"vehicle {label} no-route starts={starts.Length} goals={goals.Length}");
                Expect(!expected, $"Missing vehicle path: {label}.");
            }

            private string DescribeLane(LaneId lane)
            {
                if (lane.IsConnector)
                {
                    var connector = _graph.Connectors[lane.Index];
                    return $"junction:{connector.NodeId}/{connector.Incoming.Index}->{connector.Outgoing.Index}";
                }
                var edgeLane = _graph.EdgeLanes[lane.Index];
                return $"edge:{edgeLane.EdgeId}/lane:{lane.Index}/{(edgeLane.Forward ? "forward" : "reverse")}";
            }

            internal void Walk(string label, EntityId fromEdge, EntityId from, EntityId toEdge, EntityId to,
                bool expected = true, float minimumY = -1f)
            {
                var starts = Ends(fromEdge, from);
                var goals = Ends(toEdge, to);
                var path = new List<int>();
                foreach (int start in starts)
                foreach (int goal in goals)
                {
                    if (!_graph.FindPedestrianPath(start, goal, path)) continue;
                    _log($"pedestrian {label} route={string.Join(" ", path.Select(index => $"{index}:{_graph.Sidewalks.Edges[index].RoadEdgeId}"))}");
                    Expect(expected && path.Count > 0, $"Unexpected pedestrian path: {label}.");
                    var signals = new TrafficSignalSystemV2(_roads, _graph);
                    var citizens = new CitizenSimulationV2(_graph, signals);
                    var id = citizens.Spawn(start, goal, 0);
                    Expect(id.IsValid, $"Could not spawn walker: {label}.");
                    var destination = _graph.Sidewalks.Nodes[goal].Position;
                    using var trace = Trace("pedestrian", label);
                    for (int step = 0; step <= MaxSteps && citizens.SampleCitizenPose(id, out var point, out _, out _); step++)
                    {
                        bool arrived = (point - destination).Length < .4f;
                        if (step % 5 == 0 || arrived) Sample(trace, step, point);
                        Expect(point.Y >= minimumY, $"Walker dropped below the deck: {label}.");
                        if (arrived)
                        {
                            Expect(step > 0, $"Walker started at the destination: {label}.");
                            _log(FormattableString.Invariant($"pedestrian {label} arrived t={step * Step:F2}"));
                            return;
                        }
                        signals.Step(Step);
                        citizens.Step(Step);
                    }
                    throw new InvalidOperationException($"Walker did not reach the destination sidewalk: {label}.");
                }
                _log($"pedestrian {label} no-route starts={starts.Length} goals={goals.Length}");
                Expect(!expected && starts.Length > 0 && goals.Length > 0, $"Wrong pedestrian connectivity: {label}.");
            }

            private int[] Ends(EntityId edgeId, EntityId node)
            {
                _roads.TryGetEdge(edgeId, out var edge);
                Expect(edge.StartNode == node || edge.EndNode == node, "Sidewalk probe must use a road terminal.");
                return _graph.Sidewalks.Edges.Where(walk => walk.RoadEdgeId == edgeId)
                    .Select(walk => edge.StartNode == node ? walk.From : walk.To).Distinct().ToArray();
            }

            private StreamWriter Trace(string agent, string label)
            {
                var trace = new StreamWriter(Path.Combine(_output, $"{agent}-{label}.csv"));
                trace.WriteLine(TraceHeader);
                return trace;
            }

            private static void Sample(StreamWriter trace, int step, Vec3 point) =>
                trace.WriteLine(FormattableString.Invariant($"{step * Step:F2},{point.X:F3},{point.Y:F3},{point.Z:F3}"));
        }
    }
}
#endif
