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
            roads.AddEdge(center, s, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(200, 2, 100)), RoadKind.Street);
            roads.AddEdge(center, e, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(300, 2, 200)), RoadKind.Street);
            roads.AddEdge(center, w, CubicBezier3D.Line(new Vec3(200, 2, 200), new Vec3(100, 2, 200)), RoadKind.Street);

            Assert.True(RoadBuilderV2.TryConvertJunctionToRoundabout(roads, terrain, center,
                RoadBuilderV2.RoundaboutMediumRadius, out var undo, out var failure));
            Assert.Equal(RoadBuildFailure.None, failure);
            Assert.False(roads.TryGetNode(center, out _));
            Assert.Equal(8, roads.NodeCount); // 4 outer + 4 ring nodes
            Assert.Equal(8, roads.EdgeCount); // 4 trimmed arms + 4 ring OneWay arcs

            var lanes = new LaneGraph();
            lanes.Build(roads, terrain);
            var route = new List<LaneId>();
            Assert.True(lanes.FindVehiclePath(new Vec2(120, 198.5f), new Vec2(280, 198.5f), RoadLaneAgents.Car, route));
            Assert.True(route.Count >= 3);

            Assert.True(undo.Undo());
            Assert.True(roads.TryGetNode(center, out var restored));
            Assert.True(restored.HasTrafficLight);
            Assert.Equal(5, roads.NodeCount);
            Assert.Equal(4, roads.EdgeCount);
        }
    }
}
