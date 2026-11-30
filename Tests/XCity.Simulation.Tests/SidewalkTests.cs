using System;
using System.Collections.Generic;
using Xunit;
using static XCity.Tests.NetworkTests;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class SidewalkTests : IDisposable
    {
        public SidewalkTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Fact]
        public void HouseGetsFrontageAndPowerThroughExactlyOneSidewalkTile()
        {
            var (x, z) = FlatLand();
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x + 2, z + 1)] = Road, [(x + 3, z + 1)] = Road,
                [(x + 2, z)] = Plant,
                [(x + 2, z + 3)] = Home(),
                [(x + 3, z + 3)] = Home()
            });
            Assert.Equal(ZoneStatus.DevelopedWithoutRoad, city.GetZoneStatus(x + 2, z + 3));
            int cash = city.Money;
            Assert.True(city.TryBuildSidewalks(new[] { (x + 2, z + 2), (x + 3, z + 2), (x + 4, z + 2) }));
            Assert.Equal(cash - 3 * CitySimulation.SidewalkCost, city.Money);
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(x + 2, z + 3));
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(x + 3, z + 3));
            Assert.Equal(CitySimulation.CellIndex(x + 2, z + 1), city.BuildingAccessRoad(x + 2, z + 3));
            Assert.Equal(2, city.FindAdjacentBuildingFacing(x + 2, z + 3));
            Assert.True(city.TrySetCell(x + 2, z + 1, CellType.Empty));
            Assert.Equal(ZoneStatus.DevelopedWithoutRoad, city.GetZoneStatus(x + 2, z + 3));
            Assert.Equal(CellType.Sidewalk, city.GetCell(x + 2, z + 2).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(ZoneStatus.Developed, city.GetZoneStatus(x + 2, z + 3));
            Assert.True(city.TryUndoBuild());
            Assert.Equal(cash, city.Money);
            Assert.Equal(ZoneStatus.DevelopedWithoutRoad, city.GetZoneStatus(x + 2, z + 3));
        }

        [Fact]
        public void DiagonalRoadOrTwoLayersOfSidewalkDoNotGiveFrontage()
        {
            var (x, z) = FlatLand();
            var city = City(new Dictionary<(int, int), CityCell>
            {
                [(x + 2, z)] = Road, [(x + 2, z + 1)] = Road,
                [(x + 3, z + 3)] = Home(),
                [(x + 2, z + 4)] = Home()
            });
            Assert.True(city.TryBuildSidewalks(new[] { (x + 2, z + 2), (x + 3, z + 2), (x + 2, z + 3) }));
            Assert.Equal(-1, city.BuildingAccessRoad(x + 3, z + 3));
            Assert.Equal(-1, city.BuildingAccessRoad(x + 2, z + 4));
        }

        [Fact]
        public void RoadEditorQuotesBothSidesAndRejectsTheEntireStrokeWhenItHitsASchoolLot()
        {
            var (x, z) = FlatLand();
            var city = new CitySimulation { Sandbox = true };
            Assert.True(city.TryBuildRoad(new[] { (x, z + 2), (x + 1, z + 2), (x + 2, z + 2), (x + 3, z + 2) }, RoadType.Street));
            Assert.True(city.TrySetCell(x + 1, z + 1, CellType.School, BuildingModel.PrimarySchool));
            var tiles = new List<(int, int)>();
            Assert.True(city.SidewalkRoadRunsAlongX(x + 1, z + 2));
            Assert.Equal(SidewalkIssue.None, city.PlanSidewalkWidening(x, z + 2, x + 3, true, SidewalkSides.Both, tiles));
            Assert.Equal(8, tiles.Count);
            Assert.Equal(SidewalkIssue.Occupied, city.QuoteSidewalks(tiles, out _));
            Assert.False(city.TryBuildSidewalks(tiles));
            Assert.Equal(CellType.Empty, city.GetCell(x, z + 3).Type);
            Assert.Equal(BuildingModel.PrimarySchool, city.GetCell(x + 1, z + 1).Model);
            Assert.Equal(CellType.BuildingPart, city.GetCell(x + 2, z).Type);
            Assert.Equal(SidewalkIssue.None, city.PlanSidewalkWidening(x, z + 2, x + 3, true, SidewalkSides.Left, tiles));
            Assert.True(city.TryBuildSidewalks(tiles));
            Assert.Equal(CellType.Sidewalk, city.GetCell(x + 3, z + 3).Type);
        }

        [Fact]
        public void OneRoadBackedPathTileIsEnoughForAMultiTileHouse()
        {
            var (x, z) = FlatLand();
            var city = City(new Dictionary<(int, int), CityCell> { [(x, z + 3)] = Road });
            Assert.True(city.TrySetCell(x, z + 2, CellType.Sidewalk));
            Assert.True(city.TryBuildLot(x, z + 1, CellType.Residential, BuildingModel.Default, new BuildingFootprint(2, 2)));
            Assert.Equal(CitySimulation.CellIndex(x, z + 3), city.BuildingAccessRoad(x, z + 1));
            Assert.Equal(CitySimulation.CellIndex(x, z + 1), city.BuildingAnchorIndex(x + 1, z));
        }

        [Fact]
        public void SidewalkIsAWalkingShortcutAndAddsNoVehicleOrUtilityRoadEdges()
        {
            var graph = new RoadGraph(12, (_, _) => RoadConnections.None);
            graph.SetRoad(2, 4, true);
            graph.SetRoad(6, 4, true);
            for (int x = 3; x <= 5; x++) graph.SetSidewalk(x, 4, true);
            var route = new List<int>();
            Assert.True(graph.TryFindWalkPath(2, 4, 6, 4, route, 100));
            Assert.Equal(new[] { 1, 1, 1, 1 }, route);
            Assert.False(graph.TryFindPath(2, 4, 6, 4, route));
            Assert.Equal(RoadConnections.None, graph.GetConnections(2, 4));
            graph.SetSidewalk(4, 4, false);
            Assert.False(graph.TryFindWalkPath(2, 4, 6, 4, route, 100));
        }

        [Fact]
        public void WalkingStraightAcrossARoadBetweenSidewalksRequiresACrosswalk()
        {
            var graph = new RoadGraph(12, (_, _) => RoadConnections.None);
            for (int x = 3; x <= 7; x++) graph.SetRoad(x, 5, true);
            graph.SetSidewalk(5, 4, true);
            graph.SetSidewalk(5, 6, true);
            var route = new List<int>();
            Assert.False(graph.CanWalkTurn(5, 5, 3, 3));
            Assert.False(graph.TryFindWalkPath(5, 4, 5, 6, route, 100));
            graph.SetEdit(5, 5, RoadEditRules.Crosswalk);
            Assert.True(graph.CanWalkTurn(5, 5, 3, 3));
            Assert.True(graph.TryFindWalkPath(5, 4, 5, 6, route, 100));
            Assert.Equal(new[] { 3, 3 }, route);
        }

        [Fact]
        public void SaveRoundTripKeepsSidewalksAndOldSavesStillLoad()
        {
            var (x, z) = FlatLand();
            var city = City(new Dictionary<(int, int), CityCell> { [(x + 2, z + 1)] = Road });
            CitySnapshot old = city.CreateSnapshot();
            old.schemaVersion = 38;
            Assert.True(CitySimulation.TryRestore(old, out _));
            Assert.True(city.TrySetCell(x + 2, z + 2, CellType.Sidewalk));
            CitySnapshot save = city.CreateSnapshot();
            Assert.Equal(CitySimulation.CurrentSchemaVersion, save.schemaVersion);
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation restored));
            save.schemaVersion = 39;
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation legacySidewalk));
            Assert.Equal(CellType.Sidewalk, legacySidewalk.GetCell(x + 2, z + 2).Type);
            Assert.Equal(CellType.Sidewalk, restored.GetCell(x + 2, z + 2).Type);
            Assert.Equal(CitySimulation.CellIndex(x + 2, z + 1), restored.BuildingAccessRoad(x + 2, z + 3));
            Assert.True(restored.TrySetCell(x + 2, z + 2, CellType.Empty));
            Assert.Equal(-1, restored.BuildingAccessRoad(x + 2, z + 3));
            save.schemaVersion = 39;
            Assert.True(CitySimulation.TryRestore(save, out CitySimulation legacy));
            Assert.Equal(CellType.Sidewalk, legacy.GetCell(x + 2, z + 2).Type);
        }

        private static CityCell Home() => new CityCell { Type = CellType.Residential, Level = 1, Height = 2.6f };

        private static (int, int) FlatLand()
        {
            for (int x = 155; x < CitySimulation.GridSize - 7; x++)
            for (int z = 169; z < CitySimulation.GridSize - 7; z++)
            {
                bool fits = true;
                for (int dx = 0; dx < 7 && fits; dx++)
                for (int dz = 0; dz < 7 && fits; dz++)
                    fits = WorldTerrain.IsLand(x + dx, z + dz) && !WorldTerrain.IsSlope(x + dx, z + dz);
                if (fits) return (x, z);
            }
            throw new InvalidOperationException("No flat land for the sidewalk fixture.");
        }
    }
}
