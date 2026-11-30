using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class ZoneBuildingTests : IDisposable
    {
        public ZoneBuildingTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(CellType.Residential, BuildingModel.RowHouse)]
        [InlineData(CellType.Commercial, BuildingModel.Market)]
        [InlineData(CellType.Industrial, BuildingModel.Workshop)]
        public void PlayerBuildRequiresRoadFrontageAndDoesNotChargeRejectedCells(CellType type, BuildingModel model)
        {
            var city = NetworkTests.City(new Dictionary<(int, int), CityCell>());
            var (x, z) = FindFlatLand();
            var lot = new[] { (x, z) };
            int money = city.Money;
            Assert.False(city.TryBuildZoneStroke(lot, type, model, 0));
            Assert.Equal(money, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);

            Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
            money = city.Money;
            Assert.True(city.TryBuildZoneStroke(lot, type, model, 0));
            Assert.Equal(money - BuildingCatalog.Get(model).Cost, city.Money);
            Assert.Equal(model, city.GetCell(x, z).Model);
            Assert.Equal(0, city.GetCell(x, z).Style);
            Assert.Null(city.CreateSnapshot().buildingStyles);
        }

        [Fact]
        public void PlayerBuildAcceptsGentleSlopesLikeEveryOtherBuilding()
        {
            WorldTerrain.Use(new MapSpec(MapStyle.Continent, 39359));
            var city = new CitySimulation { Sandbox = true };
            for (int x = 2; x < CitySimulation.GridSize - 2; x++)
            for (int z = 2; z < CitySimulation.GridSize - 2; z++)
            {
                if (!WorldTerrain.IsSlope(x, z) || !CitySimulation.IsBuildable(x, z, CellType.Residential) ||
                    !city.TrySetCell(x, z + 1, CellType.Road)) continue;
                Assert.True(city.TryQuoteZoneBuilding(x, z, CellType.Residential, BuildingModel.RowHouse, out _));
                Assert.True(city.TryBuildZoneStroke(new[] { (x, z) }, CellType.Residential, BuildingModel.RowHouse, 0));
                return;
            }
            Assert.Fail("No gentle slope beside a buildable road tile on this map");
        }

        [Fact]
        public void SixLotsShareTheChosenStyleAndUndoTogetherWhileDisconnectedLotsAreSkipped()
        {
            var city = NetworkTests.City(new Dictionary<(int, int), CityCell>());
            var (x, z) = FindFlatLand();
            var row = Enumerable.Range(x, 6).Select(tx => (tx, z)).ToArray();
            Assert.True(city.TryBuildRoad(row.Select(p => (p.tx, p.z + 1)), RoadType.Street));
            int money = city.Money;
            var disconnected = (x, z - 1);
            Assert.True(city.TryBuildZoneStroke(row.Append(disconnected), CellType.Residential, BuildingModel.RowHouse, 2));
            foreach (var (tx, tz) in row) Assert.Equal(2, city.GetCell(tx, tz).Style);
            Assert.Equal(CellType.Empty, city.GetCell(disconnected.x, disconnected.Item2).Type);
            Assert.Equal(money - 6 * BuildingCatalog.Get(BuildingModel.RowHouse).Cost, city.Money);
            Assert.True(city.TryUndoBuild());
            foreach (var (tx, tz) in row) Assert.Equal(CellType.Empty, city.GetCell(tx, tz).Type);
            Assert.Equal(money, city.Money);
        }

        [Fact]
        public void OnlyExplicitStylesAreSavedAndSchema31LoadsAllLotsAsAutomatic()
        {
            var city = NetworkTests.City(new Dictionary<(int, int), CityCell>());
            var (x, z) = FindFlatLand();
            Assert.True(city.TryBuildRoad(new[] { (x, z + 1), (x + 1, z + 1) }, RoadType.Street));
            Assert.True(city.TryBuildZoneStroke(new[] { (x, z) }, CellType.Residential, BuildingModel.RowHouse, 0));
            Assert.True(city.TryBuildZoneStroke(new[] { (x + 1, z) }, CellType.Residential, BuildingModel.RowHouse, 3));

            var options = new JsonSerializerOptions { IncludeFields = true };
            CitySnapshot snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(CitySimulation.CurrentSchemaVersion, snapshot.schemaVersion);
            var entry = Assert.Single(snapshot.buildingStyles);
            Assert.Equal(CitySimulation.CellIndex(x + 1, z), entry.index);
            Assert.Equal(3, entry.style);
            Assert.All(snapshot.cells, cell => Assert.Equal(0, cell.Style));
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            Assert.Equal(0, restored.GetCell(x, z).Style);
            Assert.Equal(3, restored.GetCell(x + 1, z).Style);

            snapshot.schemaVersion = 31;
            snapshot.buildingStyles = null;
            Assert.True(CitySimulation.TryRestore(snapshot, out var migrated));
            Assert.Equal(0, migrated.GetCell(x, z).Style);
            Assert.Equal(0, migrated.GetCell(x + 1, z).Style);
        }

        [Theory]
        [InlineData(4, 4)]
        [InlineData(6, 0)]
        public void UpgradeKeepsAnAvailableStyleAndFallsBackToAutomaticOtherwise(byte style, byte expected)
        {
            var cell = new CityCell { Type = CellType.Residential, Level = 1, Height = 3.4f, Style = style };
            Assert.Equal(style, BuildingStyleCatalog.NormalizeStyle(cell, cell.Style));
            cell.Level++;
            cell.Height += .9f;
            Assert.Equal(expected, BuildingStyleCatalog.NormalizeStyle(cell, cell.Style));
        }

        [Fact]
        public void CoverageStopsAtTheRequestedDepthOrTheFirstWaterSlopeOrBuilding()
        {
            var (x, z) = FindFlatLand();
            var city = NetworkTests.City(new Dictionary<(int, int), CityCell>());
            Assert.True(city.TrySetCell(x, z, CellType.Road));
            Assert.Equal(1, Depth(x + 1, z, 1));
            Assert.Equal(0, Depth(x + 2, z, 1));
            Assert.Equal(2, Depth(x + 2, z, 2));
            Assert.Equal(3, Depth(x + 3, z, 3));
            Assert.Equal(0, Depth(x + 4, z, 3));
            Assert.True(city.TryBuildZoneStroke(new[] { (x + 1, z) }, CellType.Industrial, BuildingModel.Workshop, 0));
            Assert.Equal(0, Depth(x + 1, z, 3));
            Assert.Equal(0, Depth(x + 2, z, 3));

            Assert.True(city.TrySetCell(x + 4, z + 2, CellType.Road));
            // Gentle slopes take buildings like everywhere else; raise until the slope is too steep to build on.
            for (int step = 0; step < 6 && CitySimulation.IsBuildable(x + 4, z + 3, CellType.Residential); step++)
                Assert.True(city.TryTerraform(new[] { (x + 4, z + 3) }, TerrainTool.Raise));
            Assert.False(CitySimulation.IsBuildable(x + 4, z + 3, CellType.Residential));
            Assert.Equal(0, Depth(x + 4, z + 3, 3));
            Assert.False(city.TryBuildZoneStroke(new[] { (x + 4, z + 3) }, CellType.Residential, BuildingModel.RowHouse, 0));
            var water = Enumerable.Range(0, CitySimulation.GridSize)
                .SelectMany(wx => Enumerable.Range(0, CitySimulation.GridSize).Select(wz => (wx, wz)))
                .First(p => !WorldTerrain.IsLand(p.wx, p.wz));
            Assert.Equal(0, Depth(water.wx, water.wz, 3));

            int Depth(int tx, int tz, int size) => ZoneBuildCoverage.Distance(tx, tz, size, city.IsOpenZoneTile, city.HasZoneRoadAccess);
        }

        private static (int X, int Z) FindFlatLand()
        {
            var (x0, z0) = WorldTerrain.Start;
            for (int x = x0 - 45; x < x0 + 45; x++)
            for (int z = z0 - 45; z < z0 + 45; z++)
                if (Enumerable.Range(x, 6).All(tx =>
                    Enumerable.Range(z - 1, 5).All(tz => WorldTerrain.IsLand(tx, tz) && !WorldTerrain.IsSlope(tx, tz))))
                    return (x, z);
            throw new InvalidOperationException("No flat tiles found.");
        }
    }
}
