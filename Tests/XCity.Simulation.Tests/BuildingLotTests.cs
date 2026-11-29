using System;
using System.Collections.Generic;
using System.Text.Json;
using Xunit;

namespace XCity.Tests
{
    [Collection("WorldMap")]
    public sealed class BuildingLotTests : IDisposable
    {
        private const BuildingModel Model = BuildingModel.Clinic;
        private const CellType Type = CellType.CivicService;

        public BuildingLotTests() => WorldTerrain.Use(MapSpec.Classic);
        public void Dispose() => WorldTerrain.Use(MapSpec.Classic);

        [Theory]
        [InlineData(2, 2, 0)]
        [InlineData(3, 3, 0)]
        [InlineData(2, 3, 0)]
        [InlineData(2, 3, 1)]
        [InlineData(2, 3, 2)]
        [InlineData(2, 3, 3)]
        [InlineData(6, 6, 0)]
        [InlineData(8, 1, 0)]
        [InlineData(8, 8, 3)]
        public void LotTurnsAndRoundTripsAsOneBuilding(int width, int depth, int turns)
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            var (dx, dz) = turns switch { 1 => (1, 0), 2 => (0, -1), 3 => (-1, 0), _ => (0, 1) };
            Assert.True(city.TrySetCell(x + dx, z + dz, CellType.Road));
            var size = new BuildingFootprint(width, depth);
            var notified = new HashSet<int>();
            city.CellChanged += (cx, cz) => notified.Add(CitySimulation.CellIndex(cx, cz));

            int initialMoney = city.Money;
            Assert.True(city.TryBuildLot(x, z, Type, Model, size));
            Assert.Equal(initialMoney - BuildingCatalog.Get(Model).Cost, city.Money);
            BuildingLot lot = city.GetBuildingLot(x, z);
            Assert.Equal(turns, lot.QuarterTurns);
            Assert.Equal(turns % 2 == 0 ? width : depth, lot.Width);
            Assert.Equal(turns % 2 == 0 ? depth : width, lot.Depth);
            Assert.Equal(turns is 1 or 2 ? x : x + lot.Width - 1, lot.MaxX);
            Assert.Equal(turns is 0 or 1 ? z : z + lot.Depth - 1, lot.MaxZ);
            Assert.Equal(width * depth, notified.Count);
            CheckLot(city, x, z, lot);

            var options = new JsonSerializerOptions { IncludeFields = true };
            var snapshot = JsonSerializer.Deserialize<CitySnapshot>(JsonSerializer.Serialize(city.CreateSnapshot(), options), options);
            Assert.Equal(2, snapshot.cells.Length);
            Assert.True(CitySimulation.TryRestore(snapshot, out var restored));
            CheckLot(restored, x, z, lot);

            int partX = lot.MinX == x ? lot.MaxX : lot.MinX;
            int partZ = lot.MinZ == z ? lot.MaxZ : lot.MinZ;
            Assert.False(city.TrySetCell(partX, partZ, CellType.Road));
            Assert.False(city.TrySetCell(x, z, CellType.Residential));
            notified.Clear();
            Assert.True(city.TrySetCell(partX, partZ, CellType.Empty));
            Assert.Equal(width * depth, notified.Count);
            for (int cx = lot.MinX; cx <= lot.MaxX; cx++)
            for (int cz = lot.MinZ; cz <= lot.MaxZ; cz++)
                Assert.Equal(CellType.Empty, city.GetCell(cx, cz).Type);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(snapshot.money, city.Money);
            CheckLot(city, x, z, lot);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(initialMoney, city.Money);
            Assert.Equal(CellType.Empty, city.GetCell(partX, partZ).Type);
        }

        [Fact]
        public void ValidatesAllTilesAndCanEnterFromTheFrontageAwayFromTheAnchor()
        {
            var city = new CitySimulation();
            var (x, z) = WorldTerrain.Start;
            var size = new BuildingFootprint(3, 3);
            Assert.Equal(LotIssue.Road, city.QuoteBuildingLot(x, z, Type, Model, size, out _, out _));
            Assert.True(city.TrySetCell(x + 2, z + 1, CellType.Road));
            Assert.True(city.TrySetCell(x + 2, z - 2, CellType.Industrial));
            Assert.Equal(LotIssue.Occupied, city.QuoteBuildingLot(x, z, Type, Model, size, out _, out _));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.TryTerraform(new[] { (x + 2, z - 2) }, TerrainTool.Raise));
            Assert.Equal(LotIssue.None, city.QuoteBuildingLot(x, z, Type, Model, size, out _, out _));
            Assert.True(city.TryTerraform(new[] { (x + 2, z - 2) }, TerrainTool.Raise));
            Assert.Equal(LotIssue.Slope, city.QuoteBuildingLot(x, z, Type, Model, size, out _, out _));
            Assert.True(city.TryUndoBuild());
            Assert.True(city.TryBuildLot(x, z, Type, Model, size));
            Assert.Equal(CitySimulation.CellIndex(x + 2, z + 1), city.BuildingAccessRoad(x, z));
        }

        [Fact]
        public void BuildingPartDemolitionAndUndoRefreshAgeCoverage()
        {
            var (x, z) = WorldTerrain.Start;
            var city = NetworkTests.City(new Dictionary<(int, int), CityCell>
            {
                [(x, z + 1)] = NetworkTests.Road,
                [(x, z + 2)] = NetworkTests.Apartment(3),
                [(x - 1, z + 1)] = NetworkTests.Plant
            });
            int before = city.HomeAges(x, z + 2).Seniors;
            Assert.True(city.TryBuildLot(x, z, Type, Model, new BuildingFootprint(2, 2)));
            var lot = city.GetBuildingLot(x, z);
            Assert.Equal(before + 3, city.HomeAges(x, z + 2).Seniors);
            Assert.True(city.TrySetCell(lot.MaxX, lot.MinZ, CellType.Empty));
            Assert.Equal(before, city.HomeAges(x, z + 2).Seniors);
            Assert.True(city.TryUndoBuild());
            Assert.Equal(before + 3, city.HomeAges(x, z + 2).Seniors);
        }

        [Fact]
        public void WaterUnderAnyTileRejectsTheWholeLot()
        {
            var city = new CitySimulation();
            var size = new BuildingFootprint(2, 2);
            for (int x = 1; x < CitySimulation.GridSize - 1; x++)
            for (int z = 1; z < CitySimulation.GridSize - 1; z++)
            {
                if (!WorldTerrain.IsLand(x, z) || !WorldTerrain.IsLand(x, z + 1) ||
                    WorldTerrain.IsLand(x + 1, z - 1)) continue;
                Assert.True(city.TrySetCell(x, z + 1, CellType.Road));
                Assert.Equal(LotIssue.Water, city.QuoteBuildingLot(x, z, Type, Model, size, out _, out _));
                Assert.False(city.TryBuildLot(x, z, Type, Model, size));
                Assert.Equal(CellType.Empty, city.GetCell(x, z).Type);
                return;
            }
            throw new InvalidOperationException("No shore suitable for the test");
        }

        private static void CheckLot(CitySimulation city, int x, int z, BuildingLot lot)
        {
            int anchor = CitySimulation.CellIndex(x, z);
            for (int cx = lot.MinX; cx <= lot.MaxX; cx++)
            for (int cz = lot.MinZ; cz <= lot.MaxZ; cz++)
            {
                Assert.Equal(anchor, city.BuildingAnchorIndex(cx, cz));
                CityCell cell = city.GetCell(cx, cz);
                Assert.Equal(cx == x && cz == z ? Model : BuildingModel.Default, cell.Model);
                Assert.Equal(cx == x && cz == z ? Type : CellType.BuildingPart, cell.Type);
            }
        }
    }
}
