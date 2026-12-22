using System;
using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public class V2RoadToolsTests
    {
        [Fact]
        public void RoadProfileSupportsCustomLanesTreesWidePedestrianAndBusLanes()
        {
            var street6 = RoadProfile.Get(RoadKind.Street, RoadProfile.EncodeLaneFlags(0, 6, hasTrees: true));
            Assert.Equal(6, street6.Lanes.Length);
            Assert.True(street6.MedianHalfWidth > 0f);
            Assert.True(street6.HasTreesDecoration);
            Assert.True(street6.HalfWidth > RoadProfile.Get(RoadKind.Avenue).HalfWidth);

            var oneWay1 = RoadProfile.Get(RoadKind.OneWay, RoadProfile.EncodeLaneFlags(0, 1, hasTrees: false));
            var oneWay3 = RoadProfile.Get(RoadKind.OneWay, RoadProfile.EncodeLaneFlags(0, 3, hasTrees: true));
            Assert.Equal(1, oneWay1.Lanes.Length);
            Assert.Equal(3, oneWay3.Lanes.Length);
            Assert.True(oneWay3.HasTreesDecoration);

            var highway6 = RoadProfile.Get(RoadKind.Highway, RoadProfile.EncodeLaneFlags(0, 6, hasTrees: false));
            Assert.Equal(6, highway6.Lanes.Length);
            Assert.False(highway6.AllowsZoning);
            // Highway is always 2-way: 3 backward, 3 forward.
            int forward = 0;
            for (int i = 0; i < highway6.Lanes.Length; i++)
                if (highway6.Lanes[i].Forward) forward++;
            Assert.Equal(3, forward);

            var widePed = RoadProfile.Get(RoadKind.Pedestrian, RoadProfile.EncodeLaneFlags(0, 2, false, widePedestrian: true));
            Assert.Equal(5f, widePed.HalfWidth);

            var busAve = RoadProfile.Get(RoadKind.Avenue, 0, RoadEditFlags.BusLane);
            Assert.Equal(4, busAve.Lanes.Length);
            Assert.Equal(RoadLaneAgents.Bus | RoadLaneAgents.Service, busAve.Lanes[0].AllowedAgents);
            Assert.Equal(RoadLaneAgents.Bus | RoadLaneAgents.Service, busAve.Lanes[3].AllowedAgents);
            Assert.Equal(RoadLaneAgents.AllVehicles, busAve.Lanes[1].AllowedAgents);
            Assert.Equal(RoadLaneAgents.AllVehicles, busAve.Lanes[2].AllowedAgents);
        }

        [Fact]
        public void NoCurbParkingAndNoCrosswalkFlagsAreHonored()
        {
            var roads = new RoadNetworkV2(512f, 16f);
            var center = roads.AddNode(new Vec3(200, 0, 200));
            var n = roads.AddNode(new Vec3(200, 0, 280));
            var s = roads.AddNode(new Vec3(200, 0, 120));
            var e = roads.AddNode(new Vec3(280, 0, 200));
            var w = roads.AddNode(new Vec3(120, 0, 200));
            var northEdge = roads.AddEdge(center, n, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(200, 0, 280)),
                RoadKind.Street, RoadElevationMode.Ground, 0, RoadEditFlags.NoCurbParking | RoadEditFlags.NoCrosswalkStart);
            roads.AddEdge(center, s, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(200, 0, 120)), RoadKind.Street);
            roads.AddEdge(center, e, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(280, 0, 200)), RoadKind.Street);
            roads.AddEdge(center, w, CubicBezier3D.Line(new Vec3(200, 0, 200), new Vec3(120, 0, 200)), RoadKind.Street);

            var junction = JunctionSolver.Solve(roads, center);
            Assert.Equal(3, junction.Crosswalks.Length);
            foreach (var cw in junction.Crosswalks)
                Assert.NotEqual(northEdge, cw.EdgeId);

            var lanes = new LaneGraph();
            lanes.Build(roads);
            var signals = new TrafficSignalSystemV2(roads, lanes);
            var fleet = new VehicleSimulationV2(roads, lanes, signals);
            Assert.True(fleet.ParkingSlots.Count > 0);
            foreach (var slot in fleet.ParkingSlots)
                Assert.NotEqual(northEdge, lanes.EdgeLanes[slot.Lane.Index].EdgeId);
        }

        [Fact]
        public void ConvertJunctionToRoundaboutBuildsOneWayRingAndUndoesCleanly()
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            for (int i = 0; i < 129 * 129; i++) terrain.SetHeight(i, 2f);
            var roads = new RoadNetworkV2(512f, 16f);
            var center = roads.AddNode(new Vec3(200, 2, 200), hasTrafficLight: true);
            var n = roads.AddNode(new Vec3(200, 2, 300));
            var s = roads.AddNode(new Vec3(200, 2, 100));
            var e = roads.AddNode(new Vec3(300, 2, 200));
            var w = roads.AddNode(new Vec3(100, 2, 200));
            roads.AddEdge(center, n, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(200, 2, 300)), RoadKind.Street);
            roads.AddEdge(s, center, CubicBezier3D.Line(new Vec3(200, 2, 100), new Vec3(200, 2, 200)), RoadKind.Street,
                editFlags: RoadEditFlags.StopSignStart | RoadEditFlags.ForceTrafficLightEnd);
            roads.AddEdge(center, e, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(300, 2, 200)), RoadKind.Street);
            roads.AddEdge(center, w, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(100, 2, 200)), RoadKind.Street);

            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, terrain, center,
                RoadBuilderV2.RoundaboutMediumRadius, out var undo, out var failure));
            Assert.Equal(RoadBuildFailure.None, failure);
            Assert.False(roads.TryGetNode(center, out _));
            Assert.Equal(8, roads.NodeCount); // 4 outer + 4 ring nodes
            Assert.Equal(8, roads.EdgeCount); // 4 trimmed arms + 4 ring OneWay arcs

            const RoadEditFlags ringFlags = RoadEditFlags.NoCurbParking | RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd;
            var ring = new HashSet<EntityId>();
            var allEdges = new List<EntityId>();
            roads.CopyEdgeIds(allEdges);
            foreach (var id in allEdges)
            {
                Assert.True(roads.TryGetEdge(id, out var edge));
                if (edge.Kind != RoadKind.OneWay) continue;
                Assert.Equal(ringFlags, edge.EditFlags);
                Assert.True(JunctionSolver.TryGetRoundaboutCenter(roads, edge, out var detectedCenter));
                Assert.InRange(Vec2.DistanceSq(new Vec2(200, 200), detectedCenter), 0f, .001f);
                ring.Add(id);
            }
            Assert.Equal(4, ring.Count);
            foreach (var id in allEdges)
            {
                if (ring.Contains(id)) continue;
                Assert.True(roads.TryGetEdge(id, out var edge));
                bool ringAtEnd = edge.StartNode == s;
                var ringNode = ringAtEnd ? edge.EndNode : edge.StartNode;
                var outside = ringAtEnd ? edge.StartNode : edge.EndNode;
                Assert.True(edge.HasYieldAt(ringNode));
                Assert.False(edge.HasYieldAt(outside));
                if (ringAtEnd) Assert.Equal(RoadEditFlags.StopSignStart | RoadEditFlags.YieldEnd, edge.EditFlags);
                var geometry = JunctionSolver.Solve(roads, ringNode, terrain);
                Assert.Equal(id, Assert.Single(geometry.Crosswalks).EdgeId);
                AssertInboundYield(geometry, id);
            }

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var route = new List<LaneId>();
            Assert.True(lanes.FindVehiclePath(new Vec2(120, 198.5f), new Vec2(280, 198.5f), RoadLaneAgents.Car, route));
            Assert.True(route.Count >= 3);

            var buildings = new BuildingManagerV2(roads, terrain, 100000);
            var saved = CitySnapshotV2.Capture(new CityEconomyV2(buildings), MapSpec.Classic);
            for (int i = 0; i < saved.RoadEdges.Length; i++)
            {
                ref var edge = ref saved.RoadEdges[i];
                edge.EditFlags &= ~(RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd |
                    RoadEditFlags.YieldStart | RoadEditFlags.YieldEnd);
            }
            Assert.Equal(SnapshotLoadResult.Success, CitySnapshotV2.Restore(saved, out var restoredCity));
            foreach (var id in ring)
            {
                Assert.True(restoredCity.Roads.TryGetEdge(id, out var edge));
                Assert.Equal(RoadEditFlags.NoCurbParking, edge.EditFlags);
                Assert.True(JunctionSolver.TryGetRoundaboutCenter(restoredCity.Roads, edge, out _));
                var junction = JunctionSolver.SolveForRendering(restoredCity.Roads, edge.StartNode, restoredCity.Terrain);
                var crosswalk = Assert.Single(junction.Crosswalks);
                Assert.DoesNotContain(crosswalk.EdgeId, ring);
                AssertInboundYield(junction, crosswalk.EdgeId);
            }

            Assert.True(undo.Undo());
            Assert.True(roads.TryGetNode(center, out var restored));
            Assert.True(restored.HasTrafficLight);
            Assert.Equal(5, roads.NodeCount);
            Assert.Equal(4, roads.EdgeCount);

            static void AssertInboundYield(JunctionGeometry geometry, EntityId id)
            {
                Assert.True(geometry.Roundabout);
                var stop = Assert.Single(geometry.StopLines);
                Assert.Equal(id, stop.EdgeId);
                Assert.True(stop.IsYield);
                var approach = Array.Find(geometry.Arms, arm => arm.EdgeId == id);
                var right = (approach.RightRoadwayEdge - approach.LeftRoadwayEdge).Normalized;
                Assert.InRange(Vec3.Dot(stop.Right - approach.CenterAtTrim, right), -.001f, .001f);
                Assert.InRange(Vec3.Dot(stop.Right - stop.Left, right), 2.99f, 3.01f);
            }
        }

        [Theory]
        [InlineData(14f)]
        [InlineData(20f)]
        [InlineData(28f)]
        public void RoundaboutInnerCurbStaysCircularThroughEachArm(float radius)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            AddArm(new Vec3(120, 0, 240), RoadKind.Avenue);
            AddArm(new Vec3(360, 0, 240), RoadKind.Avenue);
            AddArm(new Vec3(240, 0, 120), RoadKind.Street);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));

            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            var profile = RoadProfile.Get(RoadKind.OneWay, 0, RoadEditFlags.NoCurbParking);
            float islandRadius = radius - profile.HalfWidth;
            int approaches = 0;
            foreach (var id in ids)
            {
                var node = JunctionSolver.SolveForRendering(roads, id);
                if (node.Arms.Length != 3) continue;
                approaches++;
                Assert.NotEmpty(node.OuterTriangles);
                var inner = Assert.Single(node.Fillets, f =>
                    node.Arms[f.ArmIndexA].Kind == RoadKind.OneWay && node.Arms[f.ArmIndexB].Kind == RoadKind.OneWay);
                foreach (var p in inner.OuterPoints)
                    Assert.InRange(RadialDistance(p), islandRadius - .01f, islandRadius + .01f);
            }
            Assert.Equal(3, approaches);

            roads.CopyEdgeIds(ids);
            foreach (var id in ids)
            {
                Assert.True(roads.TryGetEdge(id, out var edge));
                if (edge.Kind != RoadKind.OneWay) continue;
                for (int i = 0; i <= 16; i++)
                    Assert.InRange(RadialDistance(edge.Curve.Evaluate(i / 16f)), radius - .01f, radius + .01f);
            }

            float RadialDistance(Vec3 point) => new Vec2(point.X - center.X, point.Z - center.Z).Length;
            void AddArm(Vec3 point, RoadKind kind) =>
                roads.AddEdge(junction, roads.AddNode(point), CubicBezier3D.Line(center, point), kind);
        }

        [Theory]
        [InlineData(14f)]
        [InlineData(20f)]
        [InlineData(28f)]
        public void RoundaboutShouldersFollowTheOuterCircleBeforeTurningIntoEachBranch(float radius)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            AddArm(new Vec3(120, 0, 240), RoadKind.Avenue);
            AddArm(new Vec3(360, 0, 240), RoadKind.Avenue);
            AddArm(new Vec3(240, 0, 120), RoadKind.Street);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));

            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            int shoulders = 0;
            foreach (var id in ids)
            {
                var geometry = JunctionSolver.SolveForRendering(roads, id);
                if (geometry.Arms.Length != 3) continue;
                foreach (var arc in geometry.Fillets)
                {
                    var a = geometry.Arms[arc.ArmIndexA];
                    var b = geometry.Arms[arc.ArmIndexB];
                    if (a.Kind == RoadKind.OneWay && b.Kind == RoadKind.OneWay)
                    {
                        Assert.False(arc.RoundaboutShoulder);
                        Assert.Equal(a.RightOuterEdge, arc.OuterPoints[0]);
                        Assert.Equal(b.LeftOuterEdge, arc.OuterPoints[arc.OuterPoints.Length - 1]);
                        Assert.Equal(a.RightRoadwayEdge, arc.RoadwayPoints[0]);
                        Assert.Equal(b.LeftRoadwayEdge, arc.RoadwayPoints[arc.RoadwayPoints.Length - 1]);
                        foreach (var point in arc.OuterPoints)
                            Assert.InRange((point - center).Length, radius - a.HalfWidth - .02f, radius - a.HalfWidth + .02f);
                        foreach (var point in arc.RoadwayPoints)
                            Assert.InRange((point - center).Length, radius - a.RoadwayHalfWidth - .02f, radius - a.RoadwayHalfWidth + .02f);
                        continue;
                    }
                    bool ringFirst = a.Kind == RoadKind.OneWay;
                    var ring = ringFirst ? a : b;
                    var points = arc.OuterPoints;
                    int first = ringFirst ? 0 : points.Length - 1;
                    int direction = ringFirst ? 1 : -1;
                    Assert.Equal(ringFirst ? ring.RightOuterEdge : ring.LeftOuterEdge, points[first]);
                    for (int j = 1; j <= 4; j++)
                    {
                        var point = points[first + j * direction];
                        float r = new Vec2(point.X - center.X, point.Z - center.Z).Length;
                        Assert.InRange(r, radius + ring.HalfWidth - .02f, radius + ring.HalfWidth + .02f);
                    }
                    shoulders++;
                }
            }
            Assert.Equal(6, shoulders);

            void AddArm(Vec3 point, RoadKind kind) =>
                roads.AddEdge(junction, roads.AddNode(point), CubicBezier3D.Line(center, point), kind);
        }

        [Theory]
        [InlineData(14f)]
        [InlineData(20f)]
        [InlineData(28f)]
        public void SixLaneRoundaboutApproachHasTangentShouldersOnBothSides(float radius)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            AddArm(0, 6);
            AddArm(70, 2);
            AddArm(173, 2);
            AddArm(274, 2);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));

            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            int shoulders = 0;
            foreach (var id in ids)
            {
                var geometry = JunctionSolver.SolveForRendering(roads, id);
                if (!geometry.Roundabout) continue;
                foreach (var arm in geometry.Arms)
                {
                    Assert.True(roads.TryGetEdge(arm.EdgeId, out var edge));
                    JunctionSolver.GetRenderEdgeTrims(roads, edge.Id, out float startTrim, out float endTrim, out _, out _);
                    Assert.True(startTrim + endTrim < edge.Length);
                }
                foreach (var fillet in geometry.Fillets)
                {
                    var a = geometry.Arms[fillet.ArmIndexA];
                    var b = geometry.Arms[fillet.ArmIndexB];
                    if (a.Kind == b.Kind) continue;
                    bool ringFirst = a.Kind == RoadKind.OneWay;
                    var ring = ringFirst ? a : b;
                    var branch = ringFirst ? b : a;
                    var points = fillet.OuterPoints;
                    int first = ringFirst ? 0 : points.Length - 1;
                    int last = points.Length - 1 - first;
                    int step = ringFirst ? 1 : -1;
                    for (int i = 1; i <= 4; i++)
                        Assert.InRange((points[first + step * i] - center).Length, radius + ring.HalfWidth - .02f, radius + ring.HalfWidth + .02f);
                    Assert.InRange(Vec3.Dot((points[last] - points[last - step]).Normalized, branch.OutwardTangent), .999f, 1.001f);
                    shoulders++;
                }
            }
            Assert.Equal(8, shoulders);

            void AddArm(float degrees, byte lanes)
            {
                float angle = degrees * MathF.PI / 180;
                var end = center + new Vec3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 100;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street, laneFlags: lanes);
            }
        }

        [Theory]
        [InlineData(4, false)]
        [InlineData(6, true)]
        public void SmallRoundaboutKeepsSlopedApproachesAboveTerrainAndUndoesGrading(int lanes, bool reverse)
        {
            var map = new ContinuousHeightmap(129, 4);
            var roads = new RoadNetworkV2(map.WorldSize);
            var center = new Vec3(240, 10, 240);
            var hub = roads.AddNode(center);
            var before = new float[map.VertexResolution * map.VertexResolution];
            for (int i = 0; i < before.Length; i++)
            {
                map.SetHeight(i, center.Y + (i / map.VertexResolution * map.VertexSpacing - center.X) * .04f);
            }
            byte flags = RoadProfile.EncodeLaneFlags(0, lanes, true);
            foreach (var delta in new[] { new Vec3(100, 4, 0), new Vec3(-100, -4, 0),
                         new Vec3(0, 0, 100), new Vec3(0, 0, -100) })
            {
                var end = center + delta;
                var outer = roads.AddNode(end);
                var request = new RoadBuildRequest
                {
                    StartNode = reverse ? outer : hub, EndNode = reverse ? hub : outer,
                    Curve = reverse ? CubicBezier3D.Line(end, center) : CubicBezier3D.Line(center, end),
                    Kind = RoadKind.Avenue, LaneFlags = flags
                };
                Assert.True(RoadBuilderV2.QuoteRoad(roads, map, request, out var plan), plan.Failure.ToString());
                Assert.True(RoadBuilderV2.CommitRoad(roads, map, plan, out _));
            }

            for (int i = 0; i < before.Length; i++) before[i] = map.Height(i);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, map, hub, 14, out var undo, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            int checkedArms = 0;
            foreach (var id in ids)
            {
                Assert.True(roads.TryGetEdge(id, out var edge));
                if (edge.Kind != RoadKind.Avenue) continue;
                var profile = RoadProfile.Get(edge);
                Assert.Equal(lanes, profile.Lanes.Length);
                JunctionSolver.GetRenderEdgeTrims(roads, id, out float start, out float end, out _, out _);
                for (float d = start; d < edge.Length - end; d += 1f)
                {
                    edge.Curve.SampleAtDistance(d, out var p, out var dir);
                    var right = new Vec3(dir.Z, 0, -dir.X).Normalized;
                    foreach (var lane in profile.Lanes)
                    {
                        var sample = p + right * lane.LateralOffset;
                        float ground = map.SampleHeight(sample.X, sample.Z);
                        Assert.True(ground <= p.Y + .09f,
                            $"Terrain above lane at ({sample.X:F2}, {sample.Z:F2}) by {ground - p.Y:F3} m");
                    }
                }
                checkedArms++;
            }
            Assert.Equal(4, checkedArms);
            var after = new float[before.Length];
            for (int i = 0; i < after.Length; i++) after[i] = map.Height(i);
            Assert.True(undo.Undo());
            Assert.Equal(4, roads.ConnectedEdges(hub).Count);
            for (int i = 0; i < before.Length; i++) Assert.Equal(before[i], map.Height(i));
            Assert.True(undo.Redo());
            for (int i = 0; i < after.Length; i++) Assert.Equal(after[i], map.Height(i));
        }

        [Theory]
        [InlineData(4, 4)]
        [InlineData(6, 6)]
        [InlineData(4, 6)]
        public void SmallRoundaboutWalkersFollowTheRenderedShoulders(int horizontal, int vertical)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var hub = roads.AddNode(center);
            foreach (var delta in new[] { new Vec3(100, 0, 0), new Vec3(-100, 0, 0),
                         new Vec3(0, 0, 100), new Vec3(0, 0, -100) })
            {
                var end = center + delta;
                byte flags = RoadProfile.EncodeLaneFlags(0, delta.X == 0 ? vertical : horizontal, true);
                roads.AddEdge(hub, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Avenue, laneFlags: flags);
            }
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, hub, 14, out _, out _));
            var graph = new LaneGraph();
            graph.Build(roads);
            var nodes = new List<EntityId>();
            roads.CopyNodeIds(nodes);
            int shoulders = 0;
            foreach (var node in nodes)
            {
                var g = JunctionSolver.SolveForRendering(roads, node);
                if (!g.Roundabout) continue;
                foreach (var arc in g.Fillets)
                {
                    if (!arc.RoundaboutShoulder) continue;
                    shoulders++;
                    for (int i = 0; i < arc.OuterPoints.Length; i++)
                    {
                        var expected = Vec3.Lerp(arc.RoadwayPoints[i], arc.OuterPoints[i], RoadProfile.SidewalkCenterFraction);
                        float nearest = float.MaxValue;
                        foreach (var edge in graph.Sidewalks.Edges)
                        {
                            if (!edge.IsFillet) continue;
                            foreach (var p in edge.Points) nearest = MathF.Min(nearest, (p - expected).Length);
                        }
                        Assert.True(nearest < .15f, $"Node {node}, sample {i} is {nearest:F3} m from the walk");
                    }
                }
            }
            Assert.Equal(8, shoulders);
        }

        public static IEnumerable<object[]> RoundaboutShoulderCases()
        {
            foreach (float radius in new[] { 14f, 17f, 20f, 28f })
            foreach (int lanes in new[] { 2, 4, 6 })
                yield return new object[] { radius, lanes };
        }

        [Theory]
        [MemberData(nameof(RoundaboutShoulderCases))]
        public void RoundaboutShouldersStayOutsideFourEqualApproaches(float radius, int lanes)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            foreach (var heading in new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(-1, 0, 0), new Vec3(0, 0, -1) })
            {
                var end = center + heading * 100f;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end),
                    RoadKind.Street, laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, true));
            }
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));

            var nodes = new List<EntityId>();
            roads.CopyNodeIds(nodes);
            int shoulders = 0;
            foreach (var node in nodes)
            {
                var geometry = JunctionSolver.SolveForRendering(roads, node);
                foreach (var fillet in geometry.Fillets)
                {
                    var a = geometry.Arms[fillet.ArmIndexA];
                    var b = geometry.Arms[fillet.ArmIndexB];
                    if (a.Kind == b.Kind) continue;
                    Assert.True(fillet.RoundaboutShoulder, $"{radius} m, {lanes} lanes, node {node}, corner {fillet.ArmIndexA}");
                    bool ringFirst = a.Kind == RoadKind.OneWay;
                    AssertShoulderOutline(fillet, ringFirst ? b : a, ringFirst, radius == 14f && lanes == 6);
                    shoulders++;
                }
            }
            Assert.Equal(8, shoulders);
        }

        private static void AssertShoulderOutline(FilletArc fillet, JunctionArm branch, bool ringFirst, bool allowRingSeamInside)
        {
            Assert.Equal(fillet.OuterPoints.Length, fillet.RoadwayPoints.Length);
            AssertOutline(fillet.OuterPoints, ringFirst ? branch.LeftOuterEdge : branch.RightOuterEdge, "curb");
            AssertOutline(fillet.RoadwayPoints, ringFirst ? branch.LeftRoadwayEdge : branch.RightRoadwayEdge, "roadway");

            void AssertOutline(Vec3[] points, Vec3 mouth, string surface)
            {
                var across = new Vec2(mouth.X - branch.CenterAtTrim.X, mouth.Z - branch.CenterAtTrim.Z).Normalized;
                // A fixed ring seam can already sit inside the extended approach line when
                // two wide mouths compete for the same arc. The shoulder must never dip farther in.
                var ringSeam = points[ringFirst ? 0 : points.Length - 1];
                float floor = allowRingSeamInside ? Math.Min(0f, Offset(ringSeam)) : 0f;
                for (int i = 0; i < points.Length; i++)
                {
                    var p = points[i];
                    float offset = Offset(p);
                    Assert.True(offset >= floor - .02f,
                        $"{surface} sample {i} dips {-offset:F3} m past the approach line (limit {-floor:F3} m)");
                    if (i == 0 || i == points.Length - 1) continue;
                    var previous = points[i - 1];
                    var next = points[i + 1];
                    var before = new Vec2(p.X - previous.X, p.Z - previous.Z).Normalized;
                    var after = new Vec2(next.X - p.X, next.Z - p.Z).Normalized;
                    Assert.True(Vec2.Dot(before, after) >= MathF.Cos(14 * MathF.PI / 180),
                        $"{surface} sample {i} turns {MathF.Acos(Math.Clamp(Vec2.Dot(before, after), -1f, 1f)) * 180 / MathF.PI:F1}°");
                }

                float Offset(Vec3 p) => Vec2.Dot(new Vec2(p.X - mouth.X, p.Z - mouth.Z), across);
            }
        }

        public static IEnumerable<object[]> SkewedRoundaboutCases()
        {
            foreach (float radius in new[] { 14f, 20f, 28f })
            foreach (int lanes in new[] { 2, 4, 6 })
            foreach (float skew in new[] { -45f, -35f, -20f, 20f, 35f, 45f })
                yield return new object[] { radius, lanes, skew };
        }

        [Theory]
        [MemberData(nameof(SkewedRoundaboutCases))]
        public void SkewedRoundaboutApproachKeepsTwoTangentShoulders(float radius, int lanes, float skew)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            foreach (var heading in new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(-1, 0, 0), new Vec3(0, 0, -1) })
            {
                var end = center + heading * 110f;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street);
            }
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));
            var nodes = new List<EntityId>();
            var mouth = center + new Vec3(radius, 0, 0);
            roads.QueryNodesInRadius(new Vec2(mouth.X, mouth.Z), .1f, nodes);
            var ringNode = Assert.Single(nodes);
            var edges = new List<EntityId>();
            roads.GetConnectedEdges(ringNode, edges);
            var oldBranch = Assert.Single(edges, id => roads.TryGetEdge(id, out var edge) && edge.Kind == RoadKind.Street);
            Assert.True(roads.RemoveEdge(oldBranch));
            float angle = skew * MathF.PI / 180f;
            var branchEnd = mouth + new Vec3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 110f;
            var newBranch = roads.AddEdge(ringNode, roads.AddNode(branchEnd), CubicBezier3D.Line(mouth, branchEnd),
                RoadKind.Street, laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, false));

            var geometry = JunctionSolver.SolveForRendering(roads, ringNode);
            Assert.True(geometry.Roundabout);
            Assert.Equal((geometry.RoadwayPolygon.Length - 2) * 3, geometry.RoadwayTriangles.Length);
            Assert.Equal((geometry.OuterPolygon.Length - 2) * 3, geometry.OuterTriangles.Length);
            int shoulders = 0;
            foreach (var fillet in geometry.Fillets)
            {
                var a = geometry.Arms[fillet.ArmIndexA];
                var b = geometry.Arms[fillet.ArmIndexB];
                if (a.EdgeId != newBranch && b.EdgeId != newBranch) continue;
                Assert.True(fillet.RoundaboutShoulder, $"{radius} m, {lanes} lanes, {skew}°, side {fillet.ArmIndexA}");
                Assert.Equal(fillet.OuterPoints.Length, fillet.RoadwayPoints.Length);
                bool ringFirst = b.EdgeId == newBranch;
                var ring = ringFirst ? a : b;
                var branch = ringFirst ? b : a;
                AssertShoulderOutline(fillet, branch, ringFirst, allowRingSeamInside: true);
                AssertTangent(fillet.OuterPoints, ring.HalfWidth);
                AssertTangent(fillet.RoadwayPoints, ring.RoadwayHalfWidth);
                shoulders++;

                void AssertTangent(Vec3[] points, float width)
                {
                    int start = ringFirst ? 0 : points.Length - 1;
                    int end = points.Length - 1 - start;
                    int direction = ringFirst ? 1 : -1;
                    for (int i = 1; i <= 4; i++)
                        Assert.InRange((points[start + i * direction] - center).Length, radius + width - .035f, radius + width + .035f);
                    Assert.True(Vec3.Dot((points[end] - points[end - direction]).Normalized, branch.OutwardTangent) > .995f);
                }
            }
            Assert.Equal(2, shoulders);
            var crossing = Assert.Single(geometry.Crosswalks);
            Assert.Equal(newBranch, crossing.EdgeId);
            Assert.InRange(Vec3.Dot((crossing.Right - crossing.Left).Normalized, crossing.OutwardTangent), -.001f, .001f);
            var pavement = Array.ConvertAll(geometry.RoadwayPolygon, p => new Vec2(p.X, p.Z));
            foreach (var corner in new[] { crossing.Left, crossing.Right, crossing.Left + crossing.OutwardTangent * crossing.Width,
                crossing.Right + crossing.OutwardTangent * crossing.Width })
                Assert.False(Geometry2D.PointInPolygon(new Vec2(corner.X, corner.Z), pavement));
            foreach (var id in edges)
            {
                if (!roads.TryGetEdge(id, out var ring)) continue;
                JunctionSolver.GetRenderEdgeTrims(roads, id, out float start, out float end, out _, out _);
                Assert.True(start + end < ring.Length);
            }
        }

        [Fact]
        public void SixLaneRoundaboutGhostMatchesBothMouthsAfterCommit()
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = roads.AddNode(center);
            AddArm(0, 6);
            AddArm(70, 2);
            AddArm(173, 2);
            AddArm(274, 2);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, 20, out _, out _));
            var target = center + Direction(121.5f) * 20;
            var ids = new List<EntityId>();
            roads.QueryNodesInRadius(new Vec2(target.X, target.Z), .05f, ids);
            var anchor = Assert.Single(ids);
            roads.GetConnectedEdges(anchor, ids);
            Assert.Equal(2, ids.Count);
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(center + Direction(121.5f) * 100, target),
                Kind = RoadKind.Street, LaneFlags = 6, EndNode = anchor
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan), plan.Failure.ToString());
            var ghost = RoadBuilderV2.MakePreview(plan, out var context);
            Assert.NotNull(ghost);
            Assert.NotEmpty(context);
            Assert.DoesNotContain(ids[0], context);
            Assert.DoesNotContain(ids[1], context);
            var previewApproach = Assert.Single(ghost.ConnectedEdges(anchor), id => !ids.Contains(id));
            Assert.True(ghost.TryGetEdge(previewApproach, out var edge));
            Assert.Equal(6, RoadProfile.Get(edge).Lanes.Length);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out _));
            foreach (var id in ids)
            {
                JunctionSolver.GetRenderEdgeTrims(roads, id, out float builtStart, out float builtEnd, out _, out _);
                JunctionSolver.GetRenderEdgeTrims(ghost, id, out float ghostStart, out float ghostEnd, out _, out _);
                Assert.InRange(MathF.Abs(ghostStart - builtStart), 0f, .01f);
                Assert.InRange(MathF.Abs(ghostEnd - builtEnd), 0f, .01f);
            }

            void AddArm(float degrees, byte lanes)
            {
                var end = center + Direction(degrees) * 100;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street, laneFlags: lanes);
            }

            static Vec3 Direction(float degrees)
            {
                float angle = degrees * MathF.PI / 180;
                return new Vec3(MathF.Cos(angle), 0, MathF.Sin(angle));
            }
        }

        [Fact]
        public void RoundaboutShouldersMatchAcrossAnAvenueWithAShortSplitBeforeTheMedianOpening()
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var split = new Vec3(252, 0, 240);
            var gap = new Vec3(265, 0, 240);
            var pastGap = new Vec3(281, 0, 240);
            var junction = roads.AddNode(center);
            var splitNode = roads.AddNode(split);
            var gapNode = roads.AddNode(gap);
            var farNode = roads.AddNode(pastGap);
            roads.AddEdge(junction, splitNode, CubicBezier3D.Line(center, split), RoadKind.Avenue);
            roads.AddEdge(splitNode, gapNode, CubicBezier3D.Line(split, gap), RoadKind.Avenue);
            var opening = roads.AddEdge(gapNode, farNode, CubicBezier3D.Line(gap, pastGap), RoadKind.Avenue,
                RoadElevationMode.Ground, 0, RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull);
            roads.AddEdge(farNode, roads.AddNode(new Vec3(375, 0, 240)),
                CubicBezier3D.Line(pastGap, new Vec3(375, 0, 240)), RoadKind.Avenue);
            AddArm(new Vec3(115, 0, 240), RoadKind.Avenue);
            AddArm(new Vec3(240, 0, 115), RoadKind.Street);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, 20f, out _, out _));

            var ids = new List<EntityId>();
            roads.CopyNodeIds(ids);
            var east = ShouldersAt(260f);
            var west = ShouldersAt(220f);
            Assert.Equal(2, east.Count);
            Assert.Equal(2, west.Count);
            east.Sort((a, b) => a[0].Z.CompareTo(b[0].Z));
            west.Sort((a, b) => a[0].Z.CompareTo(b[0].Z));
            for (int shoulder = 0; shoulder < east.Count; shoulder++)
            {
                Assert.Equal(west[shoulder].Length, east[shoulder].Length);
                // The last row joins a longer straight ribbon on the west, but both curved portions mirror.
                for (int i = 0; i < east[shoulder].Length - 1; i++)
                {
                    var p = east[shoulder][i];
                    var q = west[shoulder][i];
                    Assert.InRange(Vec3.DistanceSq(p, new Vec3(2f * center.X - q.X, q.Y, q.Z)), 0f, .0001f);
                }
            }
            // Both right-hand borders stay on the same circle as the left, despite the 5 m approach segment.
            foreach (var points in east)
                for (int i = 0; i <= 4; i++)
                    Assert.InRange((points[i] - center).Length, 26.68f, 26.72f);
            Assert.True(roads.TryGetEdge(opening, out var edge) && edge.OpenMedian);

            List<Vec3[]> ShouldersAt(float x)
            {
                var node = Assert.Single(ids, id => roads.TryGetNode(id, out var n) &&
                    MathF.Abs(n.Position.X - x) < .001f && MathF.Abs(n.Position.Z - 240f) < .001f);
                var geometry = JunctionSolver.SolveForRendering(roads, node);
                var result = new List<Vec3[]>();
                foreach (var arc in geometry.Fillets)
                {
                    var a = geometry.Arms[arc.ArmIndexA];
                    var b = geometry.Arms[arc.ArmIndexB];
                    if (a.Kind == b.Kind) continue;
                    var points = (Vec3[])arc.OuterPoints.Clone();
                    if (a.Kind == RoadKind.Avenue) Array.Reverse(points);
                    result.Add(points);
                }
                return result;
            }

            void AddArm(Vec3 point, RoadKind kind) =>
                roads.AddEdge(junction, roads.AddNode(point), CubicBezier3D.Line(center, point), kind);
        }

        [Theory]
        [InlineData(RoadKind.Street, false, false, RoadEditFlags.YieldEnd)]
        [InlineData(RoadKind.Street, true, false, RoadEditFlags.YieldStart)]
        [InlineData(RoadKind.Street, false, true, RoadEditFlags.YieldEnd)]
        [InlineData(RoadKind.OneWay, true, false, RoadEditFlags.None)]
        [InlineData(RoadKind.OneWay, false, false, RoadEditFlags.YieldEnd)]
        [InlineData(RoadKind.Pedestrian, false, false, RoadEditFlags.None)]
        public void NewRoundaboutApproachGetsYieldOnlyOnItsIncomingEnd(RoadKind kind, bool startsAtRing,
            bool existingNode, RoadEditFlags expected)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, AddCross(roads, center), 20f, out _, out _));
            var ring = FindEastRingArc(roads, center);
            var anchor = ring.Curve.Evaluate(existingNode ? 0f : .5f);
            // The east-facing mouth already has an arm. Use the opposite radial direction
            // for the direct-node case, stopping well before the other side of the ring.
            var free = existingNode ? anchor - new Vec3(12f, 0f, 0f) : anchor + (anchor - center).Normalized * 70f;
            var request = new RoadBuildRequest
            {
                Kind = kind,
                Curve = startsAtRing ? CubicBezier3D.Line(anchor, free) : CubicBezier3D.Line(free, anchor),
                StartSplitEdge = startsAtRing && !existingNode ? ring.Id : default,
                EndSplitEdge = !startsAtRing && !existingNode ? ring.Id : default,
                EndNode = existingNode ? ring.StartNode : default
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan), plan.Failure.ToString());
            var preview = RoadBuilderV2.MakePreview(plan, out _);
            Assert.NotNull(preview);
            var ids = new List<EntityId>();
            preview.CopyEdgeIds(ids);
            var built = Assert.Single(ids, id => preview.TryGetEdge(id, out var e) &&
                Vec3.DistanceSq(startsAtRing ? e.Curve.P3 : e.Curve.P0, free) < .001f);
            Check(preview, built);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out var undo));
            Check(roads, undo.FirstNewEdge);
            Assert.True(undo.Undo());
            Assert.False(roads.TryGetEdge(undo.FirstNewEdge, out _));

            void Check(RoadNetworkV2 network, EntityId id)
            {
                Assert.True(network.TryGetEdge(id, out var edge));
                Assert.Equal(expected, edge.EditFlags & (RoadEditFlags.YieldStart | RoadEditFlags.YieldEnd));
            }
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void NearTangentRoundaboutApproachCannotBypassAngleCheckAtAnExistingNode(bool explicitNode)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, AddCross(roads, center), 20f, out _, out _));
            var ring = FindEastRingArc(roads, center);
            var point = ring.Curve.P0;
            var nearTangent = (ring.Curve.Tangent(0) + (point - center).Normalized * .08f).Normalized;
            var request = new RoadBuildRequest
            {
                Kind = RoadKind.Street, Curve = CubicBezier3D.Line(point, point + nearTangent * 50f),
                StartNode = explicitNode ? ring.StartNode : default,
                StartSplitEdge = explicitNode ? default : ring.Id
            };

            if (!explicitNode)
            {
                var near = ring.Curve.Evaluate(.005f);
                Assert.InRange((near - point).Length, .01f, .249f);
                request.Curve = CubicBezier3D.Line(near, near + nearTangent * 50f);
            }
            Assert.False(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan));
            Assert.Equal(RoadBuildFailure.AngleTooSharp, plan.Failure);
        }

        [Theory]
        [InlineData(20f)]
        [InlineData(200f)]
        [InlineData(270f)]
        public void CircularArcHasPositiveCounterclockwiseHandlesEvenWhenSignedSweepWraps(float degrees)
        {
            var center = new Vec2(200, 200);
            const float radius = 20f;
            var start = new Vec3(center.X + radius, 0, center.Z);
            float angle = degrees * MathF.PI / 180f;
            var end = new Vec3(center.X + radius * MathF.Cos(angle), 0, center.Z + radius * MathF.Sin(angle));
            var curve = RoadBuilderV2.CircularArc(center, radius, start, end);
            Assert.True(curve.P1.Z > start.Z && curve.Length > 0f && float.IsFinite(curve.Length));
            var edge = new RoadEdge { Curve = curve, Kind = RoadKind.OneWay, EditFlags = RoadEditFlags.NoCurbParking };
            Assert.True(JunctionSolver.TryRoundaboutArcCenter(edge, out var detected));
            Assert.InRange(Vec2.Distance(detected, center), 0f, .01f);
        }

        [Fact]
        public void CircularArcKeepsAnAlmostCoincidentSeamFinite()
        {
            var start = new Vec3(20f, 0f, 0f);
            var end = new Vec3(20f, 0f, -.00005f);
            var curve = RoadBuilderV2.CircularArc(default, 20f, start, end);
            Assert.Equal(start, curve.P0);
            Assert.Equal(end, curve.P3);
            Assert.InRange(curve.Length, .00004f, .00006f);
        }

        [Fact]
        public void PairedFilletKeepsCurbWidthWhenCentralTangentSamplesCollapse()
        {
            var geometry = new JunctionGeometry { Kind = JunctionKind.Intersection, PlaneNormal = new Vec3(0f, 1f, 0f) };
            var a = new JunctionArm
            {
                TrimDistance = 1f, Azimuth = 0f, OutwardTangent = new Vec3(1f, 0f, 0f),
                SidewalkWidth = 2f, RightOuterEdge = new Vec3(0f, 0f, 0f), RightRoadwayEdge = new Vec3(0f, 0f, 2f)
            };
            var b = new JunctionArm
            {
                TrimDistance = 1f, Azimuth = .00001f, OutwardTangent = new Vec3(1f, 0f, 0f),
                SidewalkWidth = 2f, LeftOuterEdge = default, LeftRoadwayEdge = new Vec3(0f, 0f, -2f)
            };
            JunctionSolver.PairedFillet(geometry, a, b, out var road, out var curb);
            for (int i = 0; i < curb.Length; i++)
                Assert.InRange((road[i] - curb[i]).Length, 1.9999f, 2.0001f);
        }

        private static RoadEdge FindEastRingArc(RoadNetworkV2 roads, Vec3 center)
        {
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            var id = Assert.Single(ids, id => roads.TryGetEdge(id, out var edge) &&
                edge.Kind == RoadKind.OneWay && edge.Curve.P0.X > center.X + 19f);
            Assert.True(roads.TryGetEdge(id, out var ring));
            return ring;
        }

        [Theory]
        [InlineData(.07f)]
        [InlineData(.23f)]
        [InlineData(.5f)]
        [InlineData(.83f)]
        public void NewBranchPreservesTheShapeAndIslandOfBothSplitRingArcs(float split)
        {
            var roads = new RoadNetworkV2(5120);
            var center = new Vec3(4240, 0, 4240);
            var junction = AddCross(roads, center);
            const float radius = 28f;
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out _));
            var ids = new List<EntityId>();
            roads.CopyEdgeIds(ids);
            var original = Assert.Single(ids, id => roads.TryGetEdge(id, out var e) && e.Kind == RoadKind.OneWay &&
                e.Curve.P0.X > center.X + 20 && e.Curve.P3.Z > center.Z + 20);
            Assert.True(roads.TryGetEdge(original, out var arc));
            var onCurve = arc.Curve.Evaluate(split);
            var direction = (onCurve - center).Normalized;
            var request = new RoadBuildRequest
            {
                Curve = CubicBezier3D.Line(onCurve, onCurve + direction * 80f),
                Kind = RoadKind.Street,
                StartSplitEdge = original
            };
            Assert.True(RoadBuilderV2.QuoteRoad(roads, null, request, out var plan), plan.Failure.ToString());
            var preview = RoadBuilderV2.MakePreview(plan, out _);
            Assert.NotNull(preview);
            Verify(preview);
            Assert.True(RoadBuilderV2.CommitRoad(roads, null, plan, out var undo));
            Verify(roads);
            Assert.True(undo.Undo());
            Assert.True(roads.TryGetEdge(original, out _));

            void Verify(RoadNetworkV2 network)
            {
                var nodes = new List<EntityId>();
                network.QueryNodesInRadius(new Vec2(onCurve.X, onCurve.Z), .08f, nodes);
                var cut = Assert.Single(nodes);
                Assert.True(network.TryGetNode(cut, out var node));
                Assert.InRange((node.Position - center).Length, radius - .002f, radius + .002f);
                var g = JunctionSolver.SolveForRendering(network, cut);
                Assert.True(g.Roundabout);
                int children = 0;
                foreach (var arm in g.Arms)
                {
                    if (arm.Kind != RoadKind.OneWay) continue;
                    Assert.True(network.TryGetEdge(arm.EdgeId, out var child));
                    Assert.True(JunctionSolver.TryRoundaboutArcCenter(child, out var detected));
                    Assert.InRange((detected - new Vec2(center.X, center.Z)).Length, 0f, .08f);
                    Assert.True((child.EditFlags & (RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd)) ==
                        (RoadEditFlags.NoCrosswalkStart | RoadEditFlags.NoCrosswalkEnd));
                    children++;
                }
                Assert.Equal(2, children);
                var island = Assert.Single(g.Fillets, f => g.Arms[f.ArmIndexA].Kind == RoadKind.OneWay &&
                    g.Arms[f.ArmIndexB].Kind == RoadKind.OneWay);
                float innerRadius = radius - g.Arms[island.ArmIndexA].HalfWidth;
                foreach (var p in island.OuterPoints)
                    Assert.InRange((p - center).Length, innerRadius - .035f, innerRadius + .035f);
                Assert.Equal(2, Array.FindAll(g.Fillets, f => f.RoundaboutShoulder).Length);
                Assert.Single(g.Crosswalks);
            }
        }

        [Theory]
        [InlineData(14f, false)]
        [InlineData(20f, true)]
        [InlineData(28f, false)]
        public void ConversionCutsACurvedApproachAtTheActualCircleAndKeepsItsTangent(float radius, bool reverse)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            var junction = AddCross(roads, center, includeEast: false);
            var p1 = center + new Vec3(14, 0, 0);
            var p2 = center + new Vec3(32, 0, 43);
            var end = center + new Vec3(105, 0, 65);
            var far = roads.AddNode(end);
            var original = new CubicBezier3D(center, p1, p2, end);
            roads.AddEdge(reverse ? far : junction, reverse ? junction : far,
                reverse ? new CubicBezier3D(end, p2, p1, center) : original, RoadKind.Street);
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, junction, radius, out _, out var failure), failure.ToString());
            var approach = Assert.Single(roads.ConnectedEdges(far));
            Assert.True(roads.TryGetEdge(approach, out var edge));
            var mouth = reverse ? edge.Curve.P3 : edge.Curve.P0;
            Assert.InRange((mouth - center).Length, radius - .002f, radius + .002f);
            original.ClosestPoint(new Vec2(mouth.X, mouth.Z), out float t, out float gap);
            Assert.InRange(gap, 0f, .000004f);
            var tangent = reverse ? edge.Curve.Tangent(1) * -1 : edge.Curve.Tangent(0);
            Assert.InRange(Vec3.Dot(tangent, original.Tangent(t)), .99999f, 1.00001f);
        }

        [Theory]
        [InlineData(2, 4)]
        [InlineData(4, 6)]
        [InlineData(6, 2)]
        public void FourArmRoundaboutMouthFitsEachExteriorShoulderToItsOwnApproach(int northLanes, int southLanes)
        {
            var roads = new RoadNetworkV2(512);
            var center = new Vec3(240, 0, 240);
            const float radius = 28f;
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, null, AddCross(roads, center), radius, out _, out _));
            var nodes = new List<EntityId>();
            var at = center + new Vec3(radius, 0, 0);
            roads.QueryNodesInRadius(new Vec2(at.X, at.Z), .02f, nodes);
            var mouth = Assert.Single(nodes);
            var oldApproach = Assert.Single(roads.ConnectedEdges(mouth), id => roads.TryGetEdge(id, out var e) && e.Kind == RoadKind.Street);
            Assert.True(roads.RemoveEdge(oldApproach));
            var north = AddApproach(35, northLanes);
            var south = AddApproach(-35, southLanes);

            var g = JunctionSolver.SolveForRendering(roads, mouth);
            Assert.True(g.Roundabout);
            Assert.Equal(4, g.Fillets.Length);
            Assert.Equal((g.RoadwayPolygon.Length - 2) * 3, g.RoadwayTriangles.Length);
            Assert.Equal((g.OuterPolygon.Length - 2) * 3, g.OuterTriangles.Length);
            Assert.True(Assert.Single(g.Arms, a => a.EdgeId == north).RoundaboutBranchReach > 0f);
            Assert.True(Assert.Single(g.Arms, a => a.EdgeId == south).RoundaboutBranchReach > 0f);
            var joined = new HashSet<EntityId>();
            foreach (var corner in g.Fillets)
            {
                if (!corner.RoundaboutShoulder) continue;
                var a = g.Arms[corner.ArmIndexA];
                var b = g.Arms[corner.ArmIndexB];
                joined.Add(a.Kind == RoadKind.OneWay ? b.EdgeId : a.EdgeId);
                Assert.Equal(corner.RoadwayPoints.Length, corner.OuterPoints.Length);
            }
            Assert.Equal(2, joined.Count);
            Assert.Contains(north, joined);
            Assert.Contains(south, joined);
            Assert.Equal(2, g.Crosswalks.Length);

            EntityId AddApproach(float degrees, int lanes)
            {
                float angle = degrees * MathF.PI / 180f;
                var end = at + new Vec3(MathF.Cos(angle), 0, MathF.Sin(angle)) * 100;
                return roads.AddEdge(mouth, roads.AddNode(end), CubicBezier3D.Line(at, end), RoadKind.Street,
                    laneFlags: RoadProfile.EncodeLaneFlags(0, lanes, false));
            }
        }

        private static EntityId AddCross(RoadNetworkV2 roads, Vec3 center, bool includeEast = true)
        {
            var junction = roads.AddNode(center);
            foreach (var direction in new[] { new Vec3(1, 0, 0), new Vec3(0, 0, 1), new Vec3(-1, 0, 0), new Vec3(0, 0, -1) })
            {
                if (!includeEast && direction.X > 0) continue;
                var end = center + direction * 95f;
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), RoadKind.Street);
            }
            return junction;
        }

        [Theory]
        [InlineData(212f)]
        [InlineData(220f)]
        public void MediumRoundaboutWalksThroughSplitAvenueAndRestoresOriginalTopology(float splitX)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(512f, 16f);
            var center = new Vec3(200, 0, 200);
            var inner = new Vec3(splitX, 0, 200);
            var outer = new Vec3(225, 0, 200);
            var gapEnd = new Vec3(241, 0, 200);
            var east = new Vec3(300, 0, 200);
            var junction = roads.AddNode(center, hasTrafficLight: true);
            var innerNode = roads.AddNode(inner);
            var outerNode = roads.AddNode(outer);
            var gapEndNode = roads.AddNode(gapEnd);
            var eastNode = roads.AddNode(east);
            var first = roads.AddEdge(junction, innerNode, CubicBezier3D.Line(center, inner), RoadKind.Avenue);
            // Reverse the stored direction across the split to exercise orientation at the cut.
            var second = roads.AddEdge(outerNode, innerNode, CubicBezier3D.Line(outer, inner), RoadKind.Avenue,
                RoadElevationMode.Ground, 0, RoadEditFlags.NoLeftTurnStart);
            roads.SetLaneTurnMask(second, 0, LaneTurnMask.Straight);
            var third = roads.AddEdge(outerNode, gapEndNode, CubicBezier3D.Line(outer, gapEnd), RoadKind.Avenue,
                RoadElevationMode.Ground, 0, RoadEditFlags.OpenMedian | RoadEditFlags.OpenMedianFull);
            var farApproach = roads.AddEdge(gapEndNode, eastNode, CubicBezier3D.Line(gapEnd, east), RoadKind.Avenue);
            AddArm(new Vec3(100, 0, 200), RoadKind.Avenue);
            AddArm(new Vec3(200, 0, 100), RoadKind.Street);
            var originalEdges = new List<EntityId>();
            roads.CopyEdgeIds(originalEdges);
            var originalNodes = new List<EntityId>();
            roads.CopyNodeIds(originalNodes);

            var transit = new TransitSystemV2(null, null);
            var outsideStop = transit.FindOrAddStop(third, 3f, 1, out _);
            const float radius = RoadBuilderV2.RoundaboutMediumRadius;
            Assert.True(RoadBuilderV2.CanConvertJunctionToRoundabout(roads, junction, radius, out var preview, transit), preview.ToString());
            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, terrain, junction, radius,
                out var undo, out var failure, transit), failure.ToString());
            Assert.False(roads.TryGetNode(junction, out _));
            Assert.False(roads.TryGetNode(innerNode, out _));
            Assert.True(roads.TryGetNode(outerNode, out _));
            Assert.True(roads.TryGetEdge(third, out var gap) && gap.OpenMedian);
            Assert.False(roads.TryGetEdge(first, out _));
            Assert.False(roads.TryGetEdge(second, out _));
            var incident = new List<EntityId>();
            roads.GetConnectedEdges(outerNode, incident);
            var approach = Assert.Single(incident, id => id != third);
            Assert.True(roads.TryGetEdge(approach, out var trimmed));
            Assert.Equal(outerNode, trimmed.StartNode);
            Assert.Equal(RoadKind.Avenue, trimmed.Kind);
            Assert.Equal(RoadEditFlags.NoLeftTurnStart | RoadEditFlags.YieldEnd, trimmed.EditFlags);
            Assert.Equal(LaneTurnMask.Straight, roads.GetLaneTurnMask(approach, 0));
            Assert.True(transit.TryGetStop(outsideStop, out var stop) && stop.EdgeId.Value == third);
            Assert.InRange(trimmed.Curve.P3.X, 219.999f, 220.001f);

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var from = Assert.Single(lanes.EdgeLanes, lane => lane.EdgeId == farApproach && !lane.Forward && lane.LaneIndex == 0);
            var to = Assert.Single(lanes.EdgeLanes, lane => lane.EdgeId != approach && lane.EdgeId != third &&
                lane.Forward && lane.EndPos.Z < 110f);
            var route = new List<LaneId>();
            Assert.True(lanes.FindVehiclePath(from.Id, to.Id, RoadLaneAgents.Car, route));
            Assert.Contains(route, lane => !lane.IsConnector && lanes.EdgeLanes[lane.Index].EdgeId == approach);

            Assert.True(undo.Undo());
            var current = new List<EntityId>();
            roads.CopyEdgeIds(current);
            Assert.Equal(originalEdges, current);
            roads.CopyNodeIds(current);
            Assert.Equal(originalNodes, current);
            Assert.True(roads.TryGetNode(junction, out var restored) && restored.HasTrafficLight);
            Assert.True(roads.TryGetEdge(second, out var restoredEdge));
            Assert.Equal(innerNode, restoredEdge.EndNode);
            Assert.Equal(outer, restoredEdge.Curve.P0);
            Assert.Equal(LaneTurnMask.Straight, roads.GetLaneTurnMask(second, 0));
            Assert.True(undo.Redo());
            Assert.Equal(LaneTurnMask.Straight, roads.GetLaneTurnMask(approach, 0));
            Assert.False(roads.TryGetNode(innerNode, out _));
            Assert.True(roads.TryGetEdge(third, out _));

            void AddArm(Vec3 end, RoadKind kind) =>
                roads.AddEdge(junction, roads.AddNode(end), CubicBezier3D.Line(center, end), kind);
        }

        [Theory]
        [InlineData(RoadBuildFailure.RoundaboutBusStop)]
        [InlineData(RoadBuildFailure.RoundaboutMedianOpening)]
        [InlineData(RoadBuildFailure.RoundaboutElevation)]
        [InlineData(RoadBuildFailure.RoundaboutProtectedJunction)]
        [InlineData(RoadBuildFailure.TooShort)]
        public void RoundaboutProtectsApproachFeaturesAndLeavesRejectedEditUntouched(RoadBuildFailure expected)
        {
            var terrain = new ContinuousHeightmap(129, 4f);
            var roads = new RoadNetworkV2(512f, 16f);
            var center = new Vec3(200, 0, 200);
            var split = new Vec3(212, 0, 200);
            var end = new Vec3(expected == RoadBuildFailure.TooShort ? 226 : 300, 0, 200);
            var junction = roads.AddNode(center);
            var intermediate = roads.AddNode(split, hasTrafficLight: expected == RoadBuildFailure.RoundaboutProtectedJunction);
            var first = roads.AddEdge(junction, intermediate, CubicBezier3D.Line(center, split), RoadKind.Avenue);
            var second = roads.AddEdge(intermediate, roads.AddNode(end), CubicBezier3D.Line(split, end), RoadKind.Avenue,
                expected == RoadBuildFailure.RoundaboutElevation ? RoadElevationMode.Bridge : RoadElevationMode.Ground,
                0, expected == RoadBuildFailure.RoundaboutMedianOpening ? RoadEditFlags.OpenMedian : RoadEditFlags.None);
            AddArm(new Vec3(100, 0, 200), RoadKind.Avenue);
            AddArm(new Vec3(200, 0, 100), RoadKind.Street);
            var transit = new TransitSystemV2(null, null);
            if (expected == RoadBuildFailure.RoundaboutBusStop)
                transit.FindOrAddStop(first, 10f, 1, out _);
            var buildings = new BuildingManagerV2(roads, terrain, 1_000_000);
            var economy = new CityEconomyV2(buildings) { Transit = transit };
            var funds = economy.AvailableFunds;
            var version = roads.Version;

            Assert.False(RoadBuilderV2.CanConvertJunctionToRoundabout(roads, junction,
                RoadBuilderV2.RoundaboutMediumRadius, out var preview, transit));
            Assert.Equal(expected, preview);
            Assert.False(economy.TryBuildRoundabout(junction, RoadBuilderV2.RoundaboutMediumRadius,
                out var undo, out var redo, out var confirm));
            Assert.Equal(expected, confirm);
            Assert.Null(undo);
            Assert.Null(redo);
            Assert.Equal(funds, economy.AvailableFunds);
            Assert.Equal(version, roads.Version);
            Assert.Equal(5, roads.NodeCount);
            Assert.Equal(4, roads.EdgeCount);
            Assert.True(roads.TryGetEdge(second, out _));
            if (expected == RoadBuildFailure.RoundaboutBusStop) Assert.Single(transit.Stops);
            else Assert.Empty(transit.Stops);

            void AddArm(Vec3 point, RoadKind kind) =>
                roads.AddEdge(junction, roads.AddNode(point), CubicBezier3D.Line(center, point), kind);
        }

        [Fact]
        public void BusLaneRestrictsOuterLaneOnFourLaneRoadAndPreservesCarsOnTwoLaneRoad()
        {
            byte fourLanes = RoadProfile.EncodeLaneFlags(0, 4, false);
            var bus4 = RoadProfile.Get(RoadKind.Street, fourLanes, RoadEditFlags.BusLane);
            Assert.Equal(4, bus4.Lanes.Length);
            Assert.Equal(RoadLaneAgents.Bus | RoadLaneAgents.Service, bus4.Lanes[0].AllowedAgents);
            Assert.Equal(RoadLaneAgents.AllVehicles, bus4.Lanes[1].AllowedAgents);
            Assert.Equal(RoadLaneAgents.AllVehicles, bus4.Lanes[2].AllowedAgents);
            Assert.Equal(RoadLaneAgents.Bus | RoadLaneAgents.Service, bus4.Lanes[3].AllowedAgents);

            byte twoLanes = RoadProfile.EncodeLaneFlags(0, 2, false);
            var bus2 = RoadProfile.Get(RoadKind.Street, twoLanes, RoadEditFlags.BusLane);
            Assert.Equal(2, bus2.Lanes.Length);
            Assert.Equal(RoadLaneAgents.AllVehicles, bus2.Lanes[0].AllowedAgents);
            Assert.Equal(RoadLaneAgents.AllVehicles, bus2.Lanes[1].AllowedAgents);
        }

        [Fact]
        public void StopSignRequiresStopBeforeEnteringUnsignalizedJunction()
        {
            var net = new RoadNetworkV2(256);
            var center = net.AddNode(new Vec3(128, 0, 128));
            var west = net.AddNode(new Vec3(68, 0, 128));
            var east = net.AddNode(new Vec3(188, 0, 128));
            var south = net.AddNode(new Vec3(128, 0, 68));
                        net.AddEdge(west, center, CubicBezier3D.Line(new Vec3(68, 0, 128), new Vec3(128, 0, 128)),
                RoadKind.Street, RoadElevationMode.Ground, 0, RoadEditFlags.StopSignEnd);
            net.AddEdge(center, east, CubicBezier3D.Line(new Vec3(128, 0, 128), new Vec3(188, 0, 128)), RoadKind.Street);
            net.AddEdge(south, center, CubicBezier3D.Line(new Vec3(128, 0, 68), new Vec3(128, 0, 128)), RoadKind.Street);
            
            var graph = new LaneGraph(); graph.Build(net, new ContinuousHeightmap(65, 4));
            var signals = new TrafficSignalSystemV2(net, graph);
            var sim = new VehicleSimulationV2(net, graph, signals);
            var route = new List<LaneId>();
            Assert.True(graph.FindVehiclePath(new Vec2(78, 126.5f), new Vec2(178, 126.5f), RoadLaneAgents.Car, route));
            Assert.True(route.Count >= 3);
            var car = sim.Spawn(VehicleRole.Car, route, 0f, 0, float.PositiveInfinity);
            Assert.True(car.IsValid);

            float minSpeedNearStop = float.MaxValue;
            bool crossed = false;
            for (int step = 0; step < 300; step++)
            {
                sim.Step(0.1f);
                if (!sim.TryGetVehicle(car, out var agent)) break;
                if (agent.CurrentLane == route[0] && agent.Distance > 35f)
                    minSpeedNearStop = Math.Min(minSpeedNearStop, agent.Speed);
                if (agent.CurrentLane == route[route.Count - 1])
                {
                    crossed = true;
                    break;
                }
            }
            Assert.True(minSpeedNearStop <= 0.65f, $"Expected vehicle to brake at StopSign, min speed was {minSpeedNearStop}");
            Assert.True(crossed, "Expected vehicle to proceed through junction after stopping at StopSign");
        }

        [Theory]
        [InlineData(RoadKind.Street, true)]
        [InlineData(RoadKind.OneWay, true)]
        [InlineData(RoadKind.Boulevard, true)]
        [InlineData(RoadKind.Avenue, true)]
        [InlineData(RoadKind.Pedestrian, false)]
        [InlineData(RoadKind.Highway, false)]
        [InlineData(RoadKind.HighwayRamp, false)]
        public void ParkingFlagOnlyChangesPermission(RoadKind kind, bool supportsParking)
        {
            foreach (byte laneFlags in new byte[] { 0, RoadProfile.EncodeLaneFlags(0, 3, hasTrees: true) })
            foreach (var flags in new[] { RoadEditFlags.None, RoadEditFlags.BusLane })
            {
                var allowed = RoadProfile.Get(kind, laneFlags, flags);
                var forbidden = RoadProfile.Get(kind, laneFlags, flags | RoadEditFlags.NoCurbParking);
                Assert.Equal(supportsParking, allowed.CurbParkingAllowed);
                Assert.False(forbidden.CurbParkingAllowed);
                Assert.Equal(allowed.ParkingShoulder, forbidden.ParkingShoulder);
                Assert.Equal(allowed.TravelHalfWidth, forbidden.TravelHalfWidth);
                Assert.Equal(allowed.RoadwayHalfWidth, forbidden.RoadwayHalfWidth);
                Assert.Equal(allowed.HalfWidth, forbidden.HalfWidth);
                Assert.Equal(allowed.SidewalkWidth, forbidden.SidewalkWidth);
                Assert.Equal(allowed.GetGradingHalfWidth(), forbidden.GetGradingHalfWidth());
                if (supportsParking)
                    Assert.Equal(2.2f, allowed.RoadwayHalfWidth - allowed.TravelHalfWidth, 4);
            }
        }

        [Fact]
        public void ParkingSlotsFitTwoMetreCarsOutsideTravelLanesAndStopWhenDisabled()
        {
            var net = new RoadNetworkV2(512f, 16f);
            var a = net.AddNode(new Vec3(100, 0, 100));
            var b = net.AddNode(new Vec3(200, 0, 100));
            var c = net.AddNode(new Vec3(100, 0, 160));
            var d = net.AddNode(new Vec3(200, 0, 160));
            var streetEdge = net.AddEdge(a, b, CubicBezier3D.Line(new Vec3(100, 0, 100), new Vec3(200, 0, 100)), RoadKind.Street);
            var oneWayEdge = net.AddEdge(c, d, CubicBezier3D.Line(new Vec3(100, 0, 160), new Vec3(200, 0, 160)), RoadKind.OneWay);

            var lanes = new LaneGraph();
            lanes.Build(net);
            var signals = new TrafficSignalSystemV2(net, lanes);
            var fleet = new VehicleSimulationV2(net, lanes, signals);

            bool sawStreetSlot = false, sawOneWayRight = false, sawOneWayLeft = false;
            for (int i = 0; i < fleet.ParkingSlots.Count; i++)
            {
                var slot = fleet.ParkingSlots[i];
                var lane = lanes.EdgeLanes[slot.Lane.Index];
                // Check both sides of a two-metre-wide car against the adjacent lane and curb.
                Assert.True(net.TryGetEdge(lane.EdgeId, out var edge));
                var profile = RoadProfile.Get(edge);
                float center = MathF.Abs(lane.LateralOffset + slot.LateralOffset * (lane.Forward ? 1f : -1f));
                Assert.True(center - 1f >= profile.TravelHalfWidth);
                Assert.True(center + 1f <= profile.RoadwayHalfWidth);
                if (lane.EdgeId == streetEdge) sawStreetSlot = true;
                if (lane.EdgeId == oneWayEdge && slot.LateralOffset > 0f) sawOneWayRight = true;
                if (lane.EdgeId == oneWayEdge && slot.LateralOffset < 0f) sawOneWayLeft = true;
            }
            Assert.True(sawStreetSlot);
            Assert.True(sawOneWayRight);
            Assert.True(sawOneWayLeft);

            Assert.True(RoadBuilderV2.TryEditEdge(net, streetEdge, RoadKind.Street, RoadEditFlags.NoCurbParking,
                out var undo, out var failure), failure.ToString());
            Assert.False(signals.IsCurrent);
            lanes.Build(net);
            fleet = new VehicleSimulationV2(net, lanes, new TrafficSignalSystemV2(net, lanes));
            Assert.NotEmpty(fleet.ParkingSlots);
            foreach (var slot in fleet.ParkingSlots)
                Assert.NotEqual(streetEdge, lanes.EdgeLanes[slot.Lane.Index].EdgeId);

            Assert.True(undo.Undo());
            lanes.Build(net);
            fleet = new VehicleSimulationV2(net, lanes, new TrafficSignalSystemV2(net, lanes));
            Assert.Contains(fleet.ParkingSlots, slot => lanes.EdgeLanes[slot.Lane.Index].EdgeId == streetEdge);
        }

        [Fact]
        public void TryRemoveRoadSegmentCutsMiddleStartEndFullEdgeAndSupportsAtomicUndoRedo()
        {
            var net = new RoadNetworkV2(512f, 16f);
            var n0 = net.AddNode(new Vec3(100, 0, 100));
            var n1 = net.AddNode(new Vec3(200, 0, 100));
            var curve = new CubicBezier3D(new Vec3(100, 0, 100), new Vec3(133, 0, 115), new Vec3(167, 0, 115), new Vec3(200, 0, 100));
            var edgeId = net.AddEdge(n0, n1, curve, RoadKind.Street, RoadElevationMode.Ground, 0, RoadEditFlags.SolidCenterLine);
            Assert.True(net.TryGetEdge(edgeId, out var original));
            float fullLen = original.Length;

            // 1. Middle cut [30m, 70m]: splits into 2 remaining segments and supports atomic Undo/Redo.
            Assert.True(RoadBuilderV2.TryRemoveRoadSegment(net, null, edgeId, 30f, 70f, out var midUndo));
            Assert.False(net.TryGetEdge(edgeId, out _));
            Assert.Equal(2, net.EdgeCount);
            Assert.Equal(4, net.NodeCount);
            var ids = new List<EntityId>();
            net.CopyEdgeIds(ids);
            float keptTotal = 0f;
            for (int i = 0; i < ids.Count; i++)
            {
                Assert.True(net.TryGetEdge(ids[i], out var part));
                Assert.Equal(RoadKind.Street, part.Kind);
                Assert.True((part.EditFlags & RoadEditFlags.SolidCenterLine) != 0);
                keptTotal += part.Length;
            }
            Assert.InRange(keptTotal, fullLen - 41f, fullLen - 39f);

            Assert.True(midUndo.Undo());
            Assert.True(net.TryGetEdge(edgeId, out var restored));
            Assert.Equal(1, net.EdgeCount);
            Assert.Equal(2, net.NodeCount);
            Assert.Equal(fullLen, restored.Length, 2);

            Assert.True(midUndo.Redo());
            Assert.Equal(2, net.EdgeCount);
            Assert.Equal(4, net.NodeCount);
            Assert.True(midUndo.Undo());

            // 2. Start cut with < 8m snap [5m, 35m] -> snaps start to 0m, keeps 1 segment [35m, fullLen].
            Assert.True(RoadBuilderV2.TryRemoveRoadSegment(net, null, edgeId, 5f, 35f, out var startUndo));
            Assert.Equal(1, net.EdgeCount);
            Assert.Equal(2, net.NodeCount);
            Assert.False(net.TryGetNode(n0, out _));
            Assert.True(net.TryGetNode(n1, out _));
            Assert.True(startUndo.Undo());
            Assert.True(net.TryGetNode(n0, out _));
            Assert.True(net.TryGetEdge(edgeId, out _));

            // 3. End cut with < 8m snap [60m, fullLen - 4m] -> snaps end to fullLen, keeps 1 segment [0m, 60m].
            Assert.True(RoadBuilderV2.TryRemoveRoadSegment(net, null, edgeId, 60f, fullLen - 4f, out var endUndo));
            Assert.Equal(1, net.EdgeCount);
            Assert.Equal(2, net.NodeCount);
            Assert.True(net.TryGetNode(n0, out _));
            Assert.False(net.TryGetNode(n1, out _));
            Assert.True(endUndo.Undo());
            Assert.True(net.TryGetNode(n1, out _));

            // 4. Full edge snap [4m, fullLen - 4m] -> removes entire edge and orphan nodes; Undo restores it.
            Assert.True(RoadBuilderV2.TryRemoveRoadSegment(net, null, edgeId, 4f, fullLen - 4f, out var fullUndo));
            Assert.Equal(0, net.EdgeCount);
            Assert.Equal(0, net.NodeCount);
            Assert.True(fullUndo.Undo());
            Assert.Equal(1, net.EdgeCount);
            Assert.Equal(2, net.NodeCount);

            // 5. MapGate protection: cannot remove or partially cut an edge connected to a map gate.
            var gate = net.AddNode(new Vec3(300, 0, 100), isMapGate: true);
            var gateEdge = net.AddEdge(n1, gate, CubicBezier3D.Line(new Vec3(200, 0, 100), new Vec3(300, 0, 100)), RoadKind.Highway);
            Assert.False(RoadBuilderV2.TryRemoveRoadSegment(net, null, gateEdge, 25f, 65f, out var gateUndo));
            Assert.Null(gateUndo);
            Assert.True(net.TryGetEdge(gateEdge, out _));
        }
    }
}
