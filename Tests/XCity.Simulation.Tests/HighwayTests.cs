using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class HighwayTests
    {
        [Fact]
        public void StraightHighwayReservesThreeTilesAndDoesNotConnectToLocalRoadsOrHousing()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 18, 6);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(Enumerable.Range(x + 1, 13).Select(i => (i, z + 2)), RoadType.Highway));
            Assert.Equal(39, Assert.Single(city.Highways).Value.Tiles.Count);
            for (int i = x + 1; i <= x + 13; i++)
                for (int j = z + 1; j <= z + 3; j++)
                    Assert.Equal(RoadType.Highway, city.GetCell(i, j).RoadType);

            Assert.True(city.TrySetCell(x + 8, z + 4, CellType.Road));
            Assert.Equal(RoadConnections.None, city.Roads.GetConnections(x + 8, z + 4));
            Assert.Equal(-1, city.BuildingAccessRoad(x + 5, z + 4));
            Assert.False(city.Roads.CanWalkBetween(x + 8, z + 4, 2));
            Assert.False(city.TrySetCell(x + 8, z + 2, CellType.Road));

            Assert.True(city.TrySetCell(x + 8, z + 2, CellType.Empty));
            Assert.Empty(city.Highways);
            Assert.True(city.TryUndoBuild());
            Assert.Single(city.Highways);
            Assert.Equal(RoadType.Highway, city.GetCell(x + 8, z + 2).RoadType);
        }

        [Fact]
        public void MinimumRadiusRejectsOvertightTurn()
        {
            Assert.False(HighwayGeometry.TryCreate(new RoadSegment(200.5f, 200.5f, 202.5f, 200.5f,
                202.5f, 202.5f, RoadType.Highway), out _));
            Assert.True(HighwayGeometry.TryCreate(new RoadSegment(190.5f, 190.5f, 210.5f, 190.5f,
                210.5f, 210.5f, RoadType.Highway), out _));
        }

        [Fact]
        public void CurvedRoadIsDriveableInBothDirectionsAndKeepsVehiclesOnMainLanes()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 26, 26);
            var city = new CitySimulation { Sandbox = true };
            var curve = new RoadSegment(x + 2.5f, z + 2.5f, x + 22.5f, z + 2.5f,
                x + 22.5f, z + 22.5f, RoadType.Highway);
            Assert.True(city.TryBuildSegment(curve, out int id));
            var geometry = city.Highways[id];
            var route = new List<int>();
            foreach (int side in new[] { -1, 1 })
            {
                var first = geometry.Lanes.Single(e => e.Value.Side == side && e.Value.Entry == RoadConnections.None);
                var last = geometry.Lanes.Single(e => e.Value.Side == side && e.Value.Exit == RoadConnections.None);
                Assert.True(city.Roads.TryFindPath(first.Key / CitySimulation.GridSize, first.Key % CitySimulation.GridSize,
                    last.Key / CitySimulation.GridSize, last.Key % CitySimulation.GridSize, route));
                Assert.Equal(geometry.Lanes.Count(e => e.Value.Side == side) - 1, route.Count);
                foreach (var lane in geometry.Lanes.Values.Where(l => l.Side == side))
                {
                    for (int i = 0; i <= 4; i++)
                    {
                        float t = i * .25f;
                        var inner = lane.Position(t, false, out var forward);
                        var outer = lane.Position(t, true, out _);
                        Assert.InRange((outer - inner).Length, .45f, .47f);
                        Assert.InRange(forward.Length, .99f, 1.01f);
                        Assert.InRange((outer - geometry.Offset(lane.Start + (lane.End - lane.Start) * t, 0f, out _)).Length,
                            .79f, HighwayGeometry.ShoulderStart);
                    }
                }
            }

            var snapshot = city.CreateSnapshot();
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            var restored = Assert.Single(loaded.Highways).Value;
            Assert.Equal((curve.ax, curve.az, curve.cx, curve.cz, curve.bx, curve.bz),
                (restored.Segment.ax, restored.Segment.az, restored.Segment.cx, restored.Segment.cz, restored.Segment.bx, restored.Segment.bz));
            Assert.Equal(geometry.Tiles.Keys.OrderBy(k => k), restored.Tiles.Keys.OrderBy(k => k));
        }

        [Fact]
        public void HighwaySectionsJoinAtASharedEndAndUndoKeepsTheirOwnership()
        {
            WorldTerrain.Use(MapSpec.Classic);
            var (x, z) = FindLand(196, 21, 6);
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(new[] { (x + 1, z + 2), (x + 10, z + 2) }, RoadType.Highway));
            Assert.True(city.TryBuildRoad(new[] { (x + 10, z + 2), (x + 19, z + 2) }, RoadType.Highway));
            var path = new List<int>();
            Assert.True(city.Roads.TryFindPath(x + 1, z + 1, x + 19, z + 1, path));
            Assert.Equal(18, path.Count);
            Assert.True(city.Roads.TryFindPath(x + 19, z + 3, x + 1, z + 3, path));
            Assert.False(city.Roads.TryFindPath(x + 1, z + 1, x + 1, z + 3, path));

            Assert.True(city.TrySetCell(x + 7, z + 2, CellType.Empty));
            Assert.Single(city.Highways);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(2, city.Highways.Count);
            Assert.True(city.TryUndoBuild());
            Assert.Single(city.Highways);
            Assert.True(city.TryUndoBuild());
            Assert.Empty(city.Highways);
        }

        [Fact]
        public void OldSaveAndUnityEmptySparseArraysRestoreWithoutHighway()
        {
            var city = new CitySimulation();
            var snapshot = city.CreateSnapshot();
            snapshot.schemaVersion--;
            UnityJsonSaveTests.LikeJsonUtility(snapshot);
            Assert.True(CitySimulation.TryRestore(snapshot, out var loaded));
            Assert.Empty(loaded.Highways);
            Assert.Null(loaded.CreateSnapshot().highways);
        }

        [Fact]
        public void HighwayCarriesTwiceTheFlowOfAnAvenue()
        {
            Assert.Equal(2 * RoadCatalog.Capacity(RoadType.Avenue), RoadCatalog.Capacity(RoadType.Highway));
        }
    }
}
